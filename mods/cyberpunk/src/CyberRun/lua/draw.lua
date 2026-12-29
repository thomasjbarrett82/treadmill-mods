-- Draws over the game: the figures, messages, the menu, and the way ahead. Sizes are for a screen 1080 pixels high.

local draw = { broken = false }

local list, scale, width, height

local function colour(r, g, b, a) return ImGui.GetColorU32(r, g, b, a) end

local function measure(text, size)
    local w, h = ImGui.CalcTextSize(text)
    local by = size / ImGui.GetFontSize()
    return w * by, h * by
end

local function write(x, y, size, text, r, g, b)
    ImGui.ImDrawListAddText(list, size, x + 1.5 * scale, y + 1.5 * scale, colour(0, 0, 0, 0.8), text)
    ImGui.ImDrawListAddText(list, size, x, y, colour(r or 1, g or 1, b or 1, 1), text)
end

local function box(x, y, w, h, opacity)
    ImGui.ImDrawListAddRectFilled(list, x, y, x + w, y + h, colour(0.02, 0.03, 0.05, opacity), 4 * scale)
end

-- Splits a text into lines that are no wider than this.
local function wrap(text, size, widest)
    local lines, line = {}, ""
    for word in text:gmatch("%S+") do
        local longer = line == "" and word or line .. " " .. word
        if line ~= "" and measure(longer, size) > widest then
            lines[#lines + 1] = line
            line = word
        else
            line = longer
        end
    end
    if line ~= "" then lines[#lines + 1] = line end
    return lines
end

local function hud(text)
    local size, pad = 20 * scale, 10 * scale
    local w, h = measure(text, size)
    -- Left, between the messages of the game above and the vehicle's below.
    local x, y = 30 * scale, height * 0.42
    box(x - pad, y - pad, w + 2 * pad, h + 2 * pad, 0.55)
    write(x, y, size, text)
end

local function messages(notices)
    local size, y = 22 * scale, 150 * scale
    for _, n in ipairs(notices) do
        for _, line in ipairs(wrap(n.text, size, width * 0.45)) do
            local w, h = measure(line, size)
            box((width - w) / 2 - 8 * scale, y - 2 * scale, w + 16 * scale, h + 4 * scale, 0.6)
            write((width - w) / 2, y, size, line, 1, 0.93, 0.3)
            y = y + h + 4 * scale
        end
        y = y + 6 * scale
    end
end

local function menu(m)
    local size, row, pad, w = 19 * scale, 28 * scale, 12 * scale, 560 * scale
    local x, y = 40 * scale, 90 * scale
    local about = wrap(m.description or "", size * 0.9, w - 2 * pad)
    local h = (#m.lines + 2.6) * row + #about * row * 0.8 + pad
    box(x, y, w, h, 0.88)
    write(x + pad, y + pad * 0.7, size * 1.25, m.title, 1, 0.93, 0.3)
    if m.above > 0 or m.below > 0 then
        local more = (m.above > 0 and "^ " .. m.above or "") .. "   " .. (m.below > 0 and "v " .. m.below or "")
        write(x + w - pad - measure(more, size), y + pad * 0.7, size, more, 0.6, 0.7, 0.75)
    end
    y = y + row * 1.5
    for i, line in ipairs(m.lines) do
        local chosen = i == m.selected + 1
        if chosen then ImGui.ImDrawListAddRectFilled(list, x + 4 * scale, y - 3 * scale, x + w - 4 * scale, y + row - 3 * scale, colour(0.1, 0.45, 0.5, 0.9), 3 * scale) end
        write(x + pad, y, size, line.title)
        write(x + w - pad - measure(line.value, size), y, size, line.value, 0.5, 0.95, 1)
        y = y + row
    end
    y = y + row * 0.4
    for _, line in ipairs(about) do
        write(x + pad, y, size * 0.9, line, 0.75, 0.8, 0.85)
        y = y + row * 0.8
    end
end

-- Where a point in the world is on the screen, and how far away. Nil if it is behind us.
local function place(p, eye, forward)
    local dx, dy, dz = p[1] - eye.x, p[2] - eye.y, p[3] - eye.z
    local depth = dx * forward.x + dy * forward.y + dz * forward.z
    if depth < 0.5 then return nil end
    local on = Game.GetCameraSystem():ProjectPoint(Vector4.new(p[1], p[2], p[3], 1))
    if math.abs(on.x) > 1.1 or math.abs(on.y) > 1.1 then return nil end
    return width / 2 * (1 + on.x), height / 2 * (1 - on.y), depth
end

local function way(shown)
    if not shown.dots and not shown.goal then return end
    local player = Game.GetPlayer()
    if not player then return end
    local eye, forward = player:GetWorldPosition(), Game.GetCameraSystem():GetActiveCameraForward()
    eye = { x = eye.x, y = eye.y, z = eye.z + 1.7 }
    for _, dot in ipairs(shown.dots or {}) do
        local x, y, depth = place(dot, eye, forward)
        if x then ImGui.ImDrawListAddCircleFilled(list, x, y, math.max(1.5, math.min(9, 40 / depth)) * scale, colour(0.2, 0.95, 1, 0.8)) end
    end
    if shown.goal then
        local x, y = place({ shown.goal[1], shown.goal[2], shown.goal[3] + 1.5 }, eye, forward)
        if x then
            ImGui.ImDrawListAddCircleFilled(list, x, y, 8 * scale, colour(1, 0.85, 0.2, 0.95), 4)
            local w = measure(shown.label or "", 18 * scale)
            write(x - w / 2, y + 12 * scale, 18 * scale, shown.label or "", 1, 0.85, 0.2)
        end
    end
end

function draw.all(shown, notices)
    if not shown.hud and not shown.menu and not shown.dots and not shown.goal and #notices == 0 then return end
    list = ImGui.GetBackgroundDrawList()
    width, height = GetDisplayResolution()
    scale = height / 1080
    way(shown)
    if shown.hud then hud(shown.hud) end
    if shown.menu then menu(shown.menu) end
    messages(notices)
end

function draw.window(text)
    if ImGui.Begin("CyberRun") then ImGui.TextWrapped(text) end
    ImGui.End()
end

return draw
