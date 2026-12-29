#include "Game.h"
#include "Runner.h"

/// Where the game calls the mod: every frame, for every key, and when a game is loaded. All on the game's own thread.
namespace SkyRun
{
    /// Never destroyed: the bridge and Windows end what is still running when the game closes.
    static Runner* runner = nullptr;

    static void Update(RE::PlayerCharacter* self, float elapsed);
    static REL::Relocation<decltype(Update)> originalUpdate;
    static void Update(RE::PlayerCharacter* self, float elapsed)
    {
        originalUpdate(self, elapsed);
        if (runner && elapsed > 0) runner->Tick(std::min(double(elapsed), 0.1));
    }

    // --- keys ----------------------------------------------------------------------------

    /// The game's controls and its menus both get every event. The first of them to come decides for both.
    static bool KeepFromGame(const RE::InputEvent* event)
    {
        static std::array<bool, 256> kept{};
        static std::array<Stopwatch, 256> pressed;
        static std::array<bool, 256> known{};
        if (auto mouse = event->AsMouseMoveEvent(); mouse && std::abs(mouse->mouseInputX) + std::abs(mouse->mouseInputY) > 2) runner->UserLooked();
        if (auto stick = event->AsThumbstickEvent(); stick && stick->IsRight() && std::hypot(stick->xValue, stick->yValue) > 0.25f) runner->UserLooked();
        if (event->GetDevice() != RE::INPUT_DEVICE::kKeyboard) return false;
        auto button = event->AsButtonEvent();
        if (!button) return runner->Typing(); // letters
        auto key = button->GetIDCode();
        if (key >= kept.size()) return false;
        if (button->IsDown() && (!known[key] || pressed[key].Seconds() > 0.03))
        {
            known[key] = true;
            pressed[key].Restart();
            kept[key] = !Game::Paused() && runner->KeyDown(key);
        }
        else if (button->IsUp()) runner->KeyUp(key);
        return kept[key];
    }

    /// Hands on the events without those that the mod keeps, and then puts the list back as it was.
    template <class Next>
    static RE::BSEventNotifyControl Filter(RE::InputEvent* const* events, Next next)
    {
        if (!runner || !events || !*events) return next(events);
        std::vector<RE::InputEvent*> all, passed;
        for (auto e = *events; e; e = e->next)
        {
            all.push_back(e);
            if (!KeepFromGame(e)) passed.push_back(e);
        }
        if (passed.size() == all.size()) return next(events);
        auto link = [](const std::vector<RE::InputEvent*>& list) {
            for (size_t i = 0; i < list.size(); i++) list[i]->next = i + 1 < list.size() ? list[i + 1] : nullptr;
        };
        link(passed);
        RE::InputEvent* first = passed.empty() ? nullptr : passed.front();
        auto result = next(&first);
        link(all);
        return result;
    }

    using Sink = RE::BSTEventSink<RE::InputEvent*>;
    using Source = RE::BSTEventSource<RE::InputEvent*>;
    static RE::BSEventNotifyControl ProcessControls(Sink* self, RE::InputEvent* const* events, Source* source);
    static RE::BSEventNotifyControl ProcessMenus(Sink* self, RE::InputEvent* const* events, Source* source);
    static REL::Relocation<decltype(ProcessControls)> originalControls;
    static REL::Relocation<decltype(ProcessMenus)> originalMenus;
    static RE::BSEventNotifyControl ProcessControls(Sink* self, RE::InputEvent* const* events, Source* source)
    {
        return Filter(events, [&](RE::InputEvent* const* rest) { return originalControls(self, rest, source); });
    }
    static RE::BSEventNotifyControl ProcessMenus(Sink* self, RE::InputEvent* const* events, Source* source)
    {
        return Filter(events, [&](RE::InputEvent* const* rest) { return originalMenus(self, rest, source); });
    }

    // --- starting ------------------------------------------------------------------------

    static void Start()
    {
        try { runner = new Runner(); }
        catch (const std::exception& e)
        {
            Folder::Error(std::string("Could not start: ") + e.what());
            return;
        }
        Mover::Install();
        LookCamera::Install();
        originalUpdate = REL::Relocation<std::uintptr_t>(RE::VTABLE_PlayerCharacter[0]).write_vfunc(0xAD, Update);
        originalControls = REL::Relocation<std::uintptr_t>(RE::VTABLE_PlayerControls[0]).write_vfunc(0x01, ProcessControls);
        originalMenus = REL::Relocation<std::uintptr_t>(RE::VTABLE_MenuControls[0]).write_vfunc(0x01, ProcessMenus);
        SKSE::log::info("started");
    }

    static void OnMessage(SKSE::MessagingInterface::Message* message)
    {
        if (message->type == SKSE::MessagingInterface::kDataLoaded) Start();
        else if ((message->type == SKSE::MessagingInterface::kPreLoadGame || message->type == SKSE::MessagingInterface::kNewGame) && runner) runner->Loading();
    }
}

SKSEPluginLoad(const SKSE::LoadInterface* skse)
{
    SKSE::Init(skse);
    SKSE::GetMessagingInterface()->RegisterListener(SkyRun::OnMessage);
    return true;
}
