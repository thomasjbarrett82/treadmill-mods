#include "LookCamera.h"

#include "Game.h"

namespace SkyRun
{
    /// While true, the game does not turn the character to where the camera looks.
    static std::atomic<bool> loose = false;

    static void SetFreeRotationMode(RE::ThirdPersonState* self, bool sheathed);
    static REL::Relocation<decltype(SetFreeRotationMode)> originalSetFreeRotationMode;
    static void SetFreeRotationMode(RE::ThirdPersonState* self, bool sheathed)
    {
        if (loose) self->freeRotationEnabled = true;
        else originalSetFreeRotationMode(self, sheathed);
    }

    void LookCamera::Install()
    {
        REL::Relocation<std::uintptr_t> table{ RE::VTABLE_ThirdPersonState[0] };
        originalSetFreeRotationMode = table.write_vfunc(0x0D, SetFreeRotationMode);
    }

    static RE::ThirdPersonState* ThirdPerson()
    {
        auto camera = RE::PlayerCamera::GetSingleton();
        return camera && camera->IsInThirdPerson() ? static_cast<RE::ThirdPersonState*>(camera->currentState.get()) : nullptr;
    }

    void LookCamera::Update(double elapsed)
    {
        auto state = ThirdPerson();
        if (!state) // Tick gives up
        {
            auto camera = RE::PlayerCamera::GetSingleton();
            bool firstPerson = camera && camera->IsInFirstPerson();
            if (!loose) Log(firstPerson ? "first person: not looking around" : "not in third person: not looking around");
            if (firstPerson && settings.lookAround && !told)
            {
                told = true;
                overlay.Notice("Looking around works only in third person. Switch the view (F, unless you changed the key).");
            }
            return;
        }
        double walker = Game::Heading();
        // Keep the view still while the character turns under it.
        double turned = loose ? Angle::Difference(walker, body) : 0;
        body = walker;
        used = true, loose = true;
        state->freeRotationEnabled = true;
        double offset = Angle::Difference(Angle::Deg(state->freeRotation.x) - turned, 0);

        look.glances = settings.lookAround;
        look.every = settings.lookEvery, look.hold = settings.lookHold, look.sideAngle = settings.lookSideAngle, look.upAngle = settings.lookUpAngle;
        look.sights = settings.lookAround && settings.lookAtSights && Game::InTamriel() ? Sight::All() : std::span<const Sight>();
        look.eye = Game::Eye();
        look.inView = [eye = look.eye](const Sight& s) { return Game::InView(eye, s); };
        bool userIsLooking = sinceUser.Seconds() < 0.1;
        auto& down = Game::Me()->data.angle.x;
        auto aim = look.Update(elapsed, walker, { walker + offset, -Angle::Deg(down + state->freeRotation.y) }, userIsLooking);
        if (aim)
        {
            offset = Angle::Difference(aim->heading, walker);
            down = -float(Angle::Rad(aim->pitch));
            state->freeRotation.y = 0;
        }
        state->freeRotation.x = float(Angle::Rad(offset));
        Log(!aim ? "user has the camera" : look.Target() ? "looking at " + std::string(look.Target()->name) : settings.lookAround ? "looking around" : "following");
    }

    void LookCamera::Tick()
    {
        if (!used && loose) Stop();
        used = false;
    }

    void LookCamera::Stop()
    {
        look.Stop();
        loose = false;
        Log("the game has the camera");
    }

    /// Notes each change of state, to show why the camera does or does not move. Starts afresh each time.
    void LookCamera::Log(const std::string& state)
    {
        if (state == logged) return;
        logged = state;
        auto line = Text::Now() + " " + state + "\r\n";
        if (!writing) Files::Write(Folder::File(Folder::Camera), line);
        else Files::Append(Folder::File(Folder::Camera), line);
        writing = true;
    }
}
