#include "Overlay.h"

#include "Settings.h"

#include <d3d11.h>
#include <imgui.h>
#include <imgui_impl_dx11.h>
#include <wrl/client.h>

namespace SkyRun
{
    using Microsoft::WRL::ComPtr;

    static constexpr int Rows = 14;
    static constexpr ImU32 Back = IM_COL32(15, 18, 24, 200), Bar = IM_COL32(60, 120, 190, 235), Chosen = IM_COL32(230, 232, 236, 235), White = IM_COL32(255, 255, 255, 255),
        Black = IM_COL32(0, 0, 0, 255), Dim = IM_COL32(200, 205, 212, 255), Gold = IM_COL32(240, 200, 60, 230);

    // --- into the game's drawing ---------------------------------------------------------

    static Overlay* overlay = nullptr;
    using PresentFunction = HRESULT(__stdcall)(IDXGISwapChain*, UINT, UINT);
    static PresentFunction* originalPresent = nullptr;

    static HRESULT __stdcall Present(IDXGISwapChain* chain, UINT interval, UINT flags)
    {
        if (!(flags & DXGI_PRESENT_TEST)) overlay->Draw(chain);
        return originalPresent(chain, interval, flags);
    }

    void Overlay::Install()
    {
        auto renderer = RE::BSGraphics::Renderer::GetSingleton();
        auto window = renderer ? renderer->GetCurrentRenderWindow() : nullptr;
        if (!window || !window->swapChain) { Folder::Error("The game has no window to draw in: no menu and no display."); return; }
        overlay = this;
        // Entry 8 of the table is Present. Others, such as Steam, may have changed it too: then this calls theirs.
        auto entry = *reinterpret_cast<PresentFunction***>(window->swapChain) + 8;
        DWORD before;
        if (!VirtualProtect(entry, sizeof *entry, PAGE_READWRITE, &before)) { Folder::Error("Cannot draw: the game's drawing is protected."); return; }
        originalPresent = *entry;
        *entry = Present;
        VirtualProtect(entry, sizeof *entry, before, &before);
    }

    void Overlay::Draw(void* swapChain)
    {
        if (failed) return;
        auto chain = static_cast<IDXGISwapChain*>(swapChain);
        ComPtr<ID3D11Device> device;
        ComPtr<ID3D11DeviceContext> context;
        ComPtr<ID3D11Texture2D> picture;
        ComPtr<ID3D11RenderTargetView> target, before;
        ComPtr<ID3D11DepthStencilView> depthBefore;
        std::scoped_lock lock(gate);
        std::erase_if(notices, [](const Message& m) { return m.age.Seconds() > 4 + double(m.text.size()) / 20; });
        bool playing = sinceHud.Seconds() < 0.5, way = playing && sinceWay.Seconds() < 0.5;
        if (notices.empty() && !(playing && (panel || !hud.empty() || way))) return;
        if (FAILED(chain->GetDevice(IID_PPV_ARGS(&device))) || FAILED(chain->GetBuffer(0, IID_PPV_ARGS(&picture)))) return;
        device->GetImmediateContext(&context);
        D3D11_TEXTURE2D_DESC size;
        picture->GetDesc(&size);
        if (!ready)
        {
            ImGui::CreateContext();
            auto& io = ImGui::GetIO();
            io.IniFilename = io.LogFilename = nullptr;
            char windows[MAX_PATH]{};
            GetWindowsDirectoryA(windows, MAX_PATH);
            auto font = std::string(windows) + "\\Fonts\\segoeui.ttf";
            if (GetFileAttributesA(font.c_str()) == INVALID_FILE_ATTRIBUTES || !io.Fonts->AddFontFromFileTTF(font.c_str())) io.Fonts->AddFontDefault();
            if (!ImGui_ImplDX11_Init(device.Get(), context.Get()))
            {
                failed = true;
                Folder::Error("Cannot draw: no menu and no display.");
                return;
            }
            ready = true;
        }
        // Made afresh each time: keeping it would stop the game from changing its resolution.
        if (FAILED(device->CreateRenderTargetView(picture.Get(), nullptr, &target))) return;

        float width = float(size.Width), height = float(size.Height), unit = height * 0.024f;
        ImGui::GetIO().DisplaySize = { width, height };
        ImGui::GetIO().DeltaTime = 1 / 60.f;
        ImGui_ImplDX11_NewFrame();
        ImGui::NewFrame();
        ImGui::PushFont(nullptr, unit * 0.85f);
        auto draw = ImGui::GetForegroundDrawList();
        auto write = [&](float x, float y, ImU32 colour, const std::string& text, float wrap = 0) {
            draw->AddText(nullptr, 0, { x + 1, y + 1 }, Black, text.c_str(), nullptr, wrap);
            draw->AddText(nullptr, 0, { x, y }, colour, text.c_str(), nullptr, wrap);
        };
        if (way) DrawWay(width, height, unit);
        if (playing) write(width * 0.02f, height * 0.03f, White, hud);
        float top = height * 0.1f, wide = width * 0.32f; // below the compass
        for (size_t i = notices.size() > 4 ? notices.size() - 4 : 0; i < notices.size(); i++)
        {
            auto& text = notices[i].text;
            float high = ImGui::CalcTextSize(text.c_str(), nullptr, false, wide - unit).y;
            draw->AddRectFilled({ width * 0.34f, top }, { width * 0.34f + wide, top + high + unit * 0.4f }, Back, unit * 0.2f);
            write(width * 0.34f + unit * 0.5f, top + unit * 0.2f, White, text, wide - unit);
            top += high + unit * 0.7f;
        }
        if (panel && playing) DrawPanel(width * 0.02f, height * 0.2f, std::min(width * 0.36f, unit * 24), unit);
        ImGui::PopFont();
        ImGui::Render();

        context->OMGetRenderTargets(1, &before, &depthBefore);
        context->OMSetRenderTargets(1, target.GetAddressOf(), nullptr);
        ImGui_ImplDX11_RenderDrawData(ImGui::GetDrawData());
        context->OMSetRenderTargets(1, before.GetAddressOf(), depthBefore.Get());
    }

    // --- what to draw --------------------------------------------------------------------

    void Overlay::DrawPanel(float left, float top, float width, float unit)
    {
        auto draw = ImGui::GetForegroundDrawList();
        float row = unit * 1.25f, in = unit * 0.4f;
        auto line = [&](const std::string& title, const std::string& value, ImU32 back, ImU32 colour) {
            draw->AddRectFilled({ left, top }, { left + width, top + row }, back);
            float y = top + unit * 0.15f, right = left + width - in - ImGui::CalcTextSize(value.c_str()).x;
            ImVec4 room{ left, top, value.empty() ? left + width - in : right - in, top + row };
            draw->AddText(nullptr, 0, { left + in, y }, colour, title.c_str(), nullptr, 0, &room);
            draw->AddText({ right, y }, colour, value.c_str());
            top += row;
        };
        line(panel->title, panel->footer, Bar, White);
        for (auto& l : panel->lines) line(l.title, l.value, l.selected ? Chosen : Back, l.selected ? Black : White);
        if (panel->description.empty()) return;
        top += unit * 0.2f;
        float high = ImGui::CalcTextSize(panel->description.c_str(), nullptr, false, width - 2 * in).y;
        draw->AddRectFilled({ left, top }, { left + width, top + high + in }, Back);
        draw->AddText(nullptr, 0, { left + in, top + in / 2 }, Dim, panel->description.c_str(), nullptr, width - 2 * in);
    }

    void Overlay::DrawWay(float width, float height, float unit)
    {
        auto camera = RE::Main::WorldRootCamera();
        if (!camera) return;
        auto draw = ImGui::GetForegroundDrawList();
        auto place = [&](const Vec3& at) -> std::optional<ImVec4> { // x, y and the distance
            float x, y, z;
            if (!RE::NiCamera::WorldPtToScreenPt3(camera->GetRuntimeData().worldToCam, camera->GetRuntimeData2().port, { at.x, at.y, at.z }, x, y, z, 1e-5f)) return std::nullopt;
            if (z <= 0 || x < 0 || x > 1 || y < 0 || y > 1) return std::nullopt;
            auto& eye = camera->world.translate;
            return ImVec4{ x * width, (1 - y) * height, float((at - Vec3{ eye.x, eye.y, eye.z }).Length() / UnitsPerMetre), 0 };
        };
        for (auto& dot : dots)
            if (auto at = place(dot)) draw->AddCircleFilled({ at->x, at->y }, std::clamp(unit * 1.6f / at->z, 1.5f, unit * 0.35f), IM_COL32(120, 190, 255, 170));
        if (!goal) return;
        if (auto at = place(*goal + Vec3{ 0, 0, 180 }))
        {
            float s = unit * 0.45f;
            draw->AddQuadFilled({ at->x, at->y - s }, { at->x + s, at->y }, { at->x, at->y + s }, { at->x - s, at->y }, Gold);
            float w = ImGui::CalcTextSize(label.c_str()).x;
            draw->AddText({ at->x - w / 2 + 1, at->y + s + 1 }, Black, label.c_str());
            draw->AddText({ at->x - w / 2, at->y + s }, Gold, label.c_str());
        }
    }

    void Overlay::Notice(const std::string& text)
    {
        std::scoped_lock lock(gate);
        notices.push_back({ text, {} });
    }

    void Overlay::Hud(const std::string& text)
    {
        std::scoped_lock lock(gate);
        hud = text;
        sinceHud.Restart();
    }

    void Overlay::Way(std::vector<Vec3> d, const std::optional<Vec3>& g, const std::string& l)
    {
        std::scoped_lock lock(gate);
        dots = std::move(d), goal = g, label = l;
        sinceWay.Restart();
    }

    void Overlay::Menu(const MenuStack& menu)
    {
        std::optional<Panel> next;
        if (auto entry = menu.Entry())
            next = Panel{ entry->title, "", "Type, or paste with Ctrl+V. Enter saves, Delete cancels.", { { entry->Shown() + "_", "", true } } };
        else if (auto page = menu.Current())
        {
            int count = int(page->items.size()), selected = std::clamp(page->selected, 0, std::max(count - 1, 0));
            next.emplace();
            next->title = page->title;
            if (count > Rows) next->footer = std::format("{} / {}", selected + 1, count);
            if (count > 0) next->description = page->items[size_t(selected)].description();
            for (int i = MenuStack::FirstLine(selected, count, Rows), n = 0; i < count && n < Rows; i++, n++)
                next->lines.push_back({ page->items[size_t(i)].title, page->items[size_t(i)].value(), i == selected });
        }
        std::scoped_lock lock(gate);
        panel = std::move(next);
    }
}
