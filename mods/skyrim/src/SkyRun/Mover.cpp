#include "Mover.h"

#include "Game.h"

namespace SkyRun
{
    /// What the game multiplies the character's speed by, besides its own reasons. It is never saved with the game, unlike a
    /// change to the character itself.
    static std::atomic<float> speedRate = 1;

    static float GetActorValue(const RE::ActorValueOwner* self, RE::ActorValue which);
    static REL::Relocation<decltype(GetActorValue)> originalGetActorValue;
    static float GetActorValue(const RE::ActorValueOwner* self, RE::ActorValue which)
    {
        float value = originalGetActorValue(self, which);
        return which == RE::ActorValue::kSpeedMult ? value * speedRate : value;
    }

    void Mover::Install()
    {
        REL::Relocation<std::uintptr_t> table{ RE::VTABLE_PlayerCharacter[5] };
        originalGetActorValue = table.write_vfunc(0x01, GetActorValue);
    }

    void Mover::SetRate(double wanted)
    {
        if (std::abs(wanted - rate) < 0.004 || (moving && sinceRate.Seconds() < 0.03)) return;
        sinceRate.Restart();
        rate = wanted;
        speedRate = float(wanted);
        // The game works the speed out again only when what the character carries changes.
        auto values = Game::Me()->AsActorValueOwner();
        values->ModActorValue(RE::ACTOR_VALUE_MODIFIER::kDamage, RE::ActorValue::kCarryWeight, 0.1f);
        values->ModActorValue(RE::ACTOR_VALUE_MODIFIER::kDamage, RE::ActorValue::kCarryWeight, -0.1f);
    }

    void Mover::Walk(const PaceSelector& pace)
    {
        auto controls = RE::PlayerControls::GetSingleton();
        auto me = Game::Me();
        if (!controls) return;
        if (!moving)
        {
            moving = true;
            wasRunning = controls->data.running;
        }
        controls->data.autoMove = true;
        controls->data.running = pace.Current() != Gait::Walk;
        bool sprint = pace.Current() == Gait::Sprint;
        // The game ends a sprint by itself now and then.
        if (sprint || sprinting) me->GetPlayerRuntimeData().playerFlags.isSprinting = sprint;
        sprinting = sprint;
        SetRate(pace.Rate());

        if (settings.neverTired)
        {
            auto values = me->AsActorValueOwner();
            float missing = me->GetActorValueMax(RE::ActorValue::kStamina) - values->GetActorValue(RE::ActorValue::kStamina);
            if (missing > 1) values->ModActorValue(RE::ACTOR_VALUE_MODIFIER::kDamage, RE::ActorValue::kStamina, missing);
        }
    }

    void Mover::Face(double heading, double elapsed)
    {
        double now = Game::Heading(), turn = Angle::Difference(heading, now);
        // Sharp turns quickly, small ones gently.
        double most = (90 + std::abs(turn) * 2) * elapsed, step = std::clamp(turn * std::min(1.0, 6 * elapsed), -most, most);
        Game::Me()->SetHeading(float(Angle::Rad(std::fmod(now + step + 360, 360))));
    }

    void Mover::Halt()
    {
        if (!moving) return;
        moving = false;
        if (auto controls = RE::PlayerControls::GetSingleton())
        {
            controls->data.autoMove = false;
            controls->data.running = wasRunning;
        }
        if (sprinting) Game::Me()->GetPlayerRuntimeData().playerFlags.isSprinting = false;
        sprinting = false;
        SetRate(1);
    }

    void Mover::Unhurt(bool on)
    {
        // If the player turned it on in the console, it is not ours to turn off.
        if (on ? RE::PlayerCharacter::IsGodMode() : !unhurt) return;
        unhurt = on;
        if (RE::PlayerCharacter::IsGodMode() != on) Game::Me()->SetGodMode(on);
    }

    void Mover::Unnoticed(bool on)
    {
        auto lists = RE::ProcessLists::GetSingleton();
        if (!lists || (!on && !unseen)) return;
        unseen = on;
        lists->runDetection = !on;
        // Whoever is already fighting does not need to notice the player again, so end that too. true = a bounty stays.
        if (!on || sinceFight.Seconds() < 1 || !Game::Me()->IsInCombat()) return;
        sinceFight.Restart();
        lists->StopCombatAndAlarmOnActor(Game::Me(), true);
    }

    void Mover::Teleport(std::uint32_t world, const Vec3& to, double heading)
    {
        Halt();
        auto space = RE::TESForm::LookupByID<RE::TESWorldSpace>(world);
        if (!space) return;
        // What the game's own MoveTo comes down to, which the library keeps to itself.
        using Move = void(RE::TESObjectREFR*, const RE::ObjectRefHandle&, RE::TESObjectCELL*, RE::TESWorldSpace*, const RE::NiPoint3&, const RE::NiPoint3&);
        static REL::Relocation<Move> move{ RELOCATION_ID(56227, 56626) };
        move(Game::Me(), RE::ObjectRefHandle(), nullptr, space, Game::Ni(to + Vec3{ 0, 0, 16 }), RE::NiPoint3(0, 0, float(Angle::Rad(heading))));
        destination = world;
        sinceTeleport.Restart();
    }

    bool Mover::Arriving() const
    {
        if (!destination || sinceTeleport.Seconds() > 30) return false;
        auto world = Game::World();
        return sinceTeleport.Seconds() < 1 || !world || world->GetFormID() != destination || !Game::Me()->Is3DLoaded();
    }
}
