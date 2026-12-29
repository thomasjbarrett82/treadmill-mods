#include "Game.h"

namespace SkyRun
{
    RE::TESWorldSpace* Game::World()
    {
        auto cell = Me()->GetParentCell();
        return cell && !cell->IsInteriorCell() ? Me()->GetWorldspace() : nullptr;
    }

    WorldId Game::WorldName()
    {
        auto world = World();
        auto file = world ? world->GetFile(0) : nullptr;
        return file ? WorldId{ std::string(file->GetFilename()), world->GetLocalFormID() } : WorldId{};
    }

    std::vector<std::filesystem::path> Game::Plugins()
    {
        std::vector<std::filesystem::path> plugins;
        for (auto file : RE::TESDataHandler::GetSingleton()->files)
            if (file && file->GetCompileIndex() != 0xFF) plugins.push_back(std::filesystem::absolute(std::filesystem::path("Data") / file->GetFilename()));
        return plugins;
    }

    bool Game::Paused()
    {
        auto ui = RE::UI::GetSingleton();
        return !ui || ui->GameIsPaused();
    }

    bool Game::CanMove()
    {
        auto me = Me();
        auto state = me->AsActorState();
        auto controls = RE::ControlMap::GetSingleton();
        auto ui = RE::UI::GetSingleton();
        return !me->IsDead() && !me->IsOnMount() && !me->IsInKillMove() && !me->IsInRagdollState()
            && state->GetKnockState() == RE::KNOCK_STATE_ENUM::kNormal && state->GetSitSleepState() == RE::SIT_SLEEP_STATE::kNormal
            && controls && controls->IsMovementControlsEnabled() && ui && !ui->IsMenuOpen(RE::DialogueMenu::MENU_NAME);
    }

    /// The distance from 0 to 1 at which a line meets something, or none.
    static std::optional<float> Cast(const Vec3& from, const Vec3& to)
    {
        auto cell = Game::Me()->GetParentCell();
        auto world = cell ? cell->GetbhkWorld() : nullptr;
        if (!world) return std::nullopt;
        float scale = RE::bhkWorld::GetWorldScale();
        RE::bhkPickData pick;
        pick.rayInput.from = Game::Ni(from) * scale;
        pick.rayInput.to = Game::Ni(to) * scale;
        // In the character's own group, so that the ray passes through the character.
        RE::CFilter filter{};
        Game::Me()->GetCollisionFilterInfo(filter);
        pick.rayInput.filterInfo.SetSystemGroup(filter.GetSystemGroup());
        pick.rayInput.filterInfo.SetCollisionLayer(RE::COL_LAYER::kLOS);
        RE::BSReadLockGuard lock(world->worldLock);
        world->PickObject(pick);
        return pick.rayOutput.HasHit() ? std::optional(pick.rayOutput.hitFraction) : std::nullopt;
    }

    std::optional<float> Game::Ground(const Vec3& at)
    {
        constexpr float up = float(4 * UnitsPerMetre), all = float(12 * UnitsPerMetre);
        Vec3 top = at + Vec3{ 0, 0, up };
        if (auto hit = Cast(top, top - Vec3{ 0, 0, all })) return top.z - all * *hit;
        float land = 0;
        if (auto tes = RE::TES::GetSingleton(); World() && tes && tes->GetLandHeight(Ni(at), land) && land < top.z && land > top.z - all) return land;
        return std::nullopt;
    }

    std::optional<double> Game::SlopeAhead()
    {
        constexpr float metre = float(UnitsPerMetre);
        double heading = Me()->data.angle.z;
        Vec3 at = Position(), step = Vec3{ float(std::sin(heading)), float(std::cos(heading)), 0 } * (10 * metre);
        double z[3];
        for (int i = 0; i < 3; i++, at = at + step)
        {
            auto ground = Ground(at);
            if (!ground) return std::nullopt;
            z[i] = at.z = *ground;
        }
        double first = (z[1] - z[0]) / metre * 10, second = (z[2] - z[1]) / metre * 10;
        // Walls, bridges and drops are not hills.
        if (std::abs(first) > 35 || std::abs(second) > 35) return std::nullopt;
        return (first + second) / 2;
    }

    bool Game::InView(const Vec3& eye, const Sight& sight)
    {
        Vec3 to = sight.at - eye;
        double distance = to.Length(), clear = std::min(distance - sight.radius * UnitsPerMetre, 120 * UnitsPerMetre);
        return clear <= 0 || !Cast(eye, eye + to * float(clear / distance));
    }

    // --- the sky -------------------------------------------------------------------------

    static constexpr std::pair<const char*, RE::FormID> weathers[] = {
        { "The game's own", 0 }, { "Clear", 0x81A }, { "Cloudy", 0x12F89 }, { "Fog", 0xC821E }, { "Rain", 0xC821F }, { "Thunderstorm", 0xC8220 }, { "Snow", 0x4D7FB }, { "Snowstorm", 0xC8221 },
    };
    static std::string weather = weathers[0].first;

    std::vector<std::string> Sky::Weathers()
    {
        std::vector<std::string> titles;
        for (auto& w : weathers) titles.emplace_back(w.first);
        return titles;
    }

    const std::string& Sky::Weather() { return weather; }

    void Sky::SetWeather(const std::string& title)
    {
        auto sky = RE::Sky::GetSingleton();
        auto chosen = std::ranges::find_if(weathers, [&](auto& w) { return title == w.first; });
        if (!sky || chosen == std::end(weathers)) return;
        weather = title;
        if (auto form = chosen->second ? RE::TESForm::LookupByID<RE::TESWeather>(chosen->second) : nullptr) sky->ForceWeather(form, true);
        else sky->ReleaseWeatherOverride();
    }

    int Sky::Hour()
    {
        auto calendar = RE::Calendar::GetSingleton();
        return calendar && calendar->gameHour ? std::clamp(int(calendar->gameHour->value), 0, 23) : 0;
    }

    void Sky::SetHour(int hour)
    {
        if (auto calendar = RE::Calendar::GetSingleton(); calendar && calendar->gameHour) calendar->gameHour->value = float(hour);
    }
}
