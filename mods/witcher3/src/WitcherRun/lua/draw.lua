-- Draws over the game: the figures, messages, the menu, and the way ahead. TW3SE has one size of letters, and only those of
-- English, so everything is measured in them.

local draw = { broken = false }

local width, height, row, letter

local White, Yellow, Blue, Grey, Shade = 0xFFFFFFFF, 0xFFE066FF, 0x8CF0FFFF, 0xC0CCD8FF, 0x000000C0

local function plain(text) return (text:gsub("[^\n\32-\126]+", "?")) end

local function write(x, y, text, colour)
    w3.draw.text(x + 1, y + 1, Shade, text)
    w3.draw.text(x, y, colour or White, text)
end

local function measure(text) return #text * letter end

-- Splits a text into lines that are no wider than this.
local function wrap(text, widest)
    local lines, line = {}, ""
    for word in plain(text):gmatch("%S+") do
        local longer = line == "" and word or line .. " " .. word
        if line ~= "" and measure(longer) > widest then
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
    local lines, widest = {}, 0
    for line in (plain(text) .. "\n"):gmatch("(.-)\n") do
        lines[#lines + 1] = line
        widest = math.max(widest, measure(line))
    end
    -- Left, where the game shows nothing.
    local x, y = width * 0.02, height * 0.42
    w3.draw.rect(x - letter, y - row * 0.4, widest + 2 * letter, (#lines + 0.8) * row, 0x0A0A0C90)
    for i, line in ipairs(lines) do write(x, y + (i - 1) * row, line) end
end

local function messages(notices)
    local y = height * 0.14
    for _, n in ipairs(notices) do
        for _, line in ipairs(wrap(n.text, width * 0.45)) do
            local w = measure(line)
            w3.draw.rect((width - w) / 2 - letter, y - 2, w + 2 * letter, row + 2, 0x0A0A0CA0)
            write((width - w) / 2, y, line, Yellow)
            y = y + row + 2
        end
        y = y + row * 0.3
    end
end

local function menu(m)
    local w, step = 64 * letter, row * 1.35
    local x, y = width * 0.03, height * 0.09
    local about = wrap(m.description or "", w - 2 * letter)
    w3.draw.rect(x, y, w, (#m.lines + 2.2) * step + #about * row, 0x0A0A0CE0)
    write(x + letter, y + row * 0.4, plain(m.title), Yellow)
    if m.above > 0 or m.below > 0 then
        local more = (m.above > 0 and "^ " .. m.above or "") .. "   " .. (m.below > 0 and "v " .. m.below or "")
        write(x + w - letter - measure(more), y + row * 0.4, more, Grey)
    end
    y = y + step * 1.4
    for i, line in ipairs(m.lines) do
        if i == m.selected + 1 then w3.draw.rect(x + 3, y - row * 0.15, w - 6, step, 0x7A2020E0) end
        local value = plain(line.value)
        write(x + letter, y, plain(line.title))
        write(x + w - letter - measure(value), y, value, Blue)
        y = y + step
    end
    y = y + row * 0.4
    for _, line in ipairs(about) do
        write(x + letter, y, line, Grey)
        y = y + row
    end
end

-- Where a point in the world is on the screen, or nil.
local function place(x, y, z)
    local across, down = w3.camera.to_screen({ X = x, Y = y, Z = z })
    if across then return across * width, down * height end
end

local function way(shown)
    if not shown.dots and not shown.goal then return end
    local eye = w3.camera.pos()
    for _, dot in ipairs(shown.dots or {}) do
        local x, y = place(dot[1], dot[2], dot[3])
        if x then
            local far = math.sqrt((dot[1] - eye.X) ^ 2 + (dot[2] - eye.Y) ^ 2 + (dot[3] - eye.Z) ^ 2)
            local size = math.max(3, math.min(16, 80 / far)) * height / 1080
            w3.draw.rect(x - size / 2, y - size / 2, size, size, 0x40E8FFC0)
        end
    end
    if shown.goal then
        local x, y = place(shown.goal[1], shown.goal[2], shown.goal[3] + 1.5)
        if x then
            local size = height / 90
            w3.draw.rect(x - size / 2, y - size / 2, size, size, 0xFFD040F0)
            local label = plain(shown.label or "")
            write(x - measure(label) / 2, y + size, label, Yellow)
        end
    end
end

function draw.all(shown, notices)
    if not shown.hud and not shown.menu and not shown.dots and not shown.goal and #notices == 0 then return end
    width, height = w3.screen_size()
    letter, row = w3.draw.size("M")
    if letter == 0 then return end -- not before the first frame
    row = row + 2
    way(shown)
    if shown.hud then hud(shown.hud) end
    if shown.menu then menu(shown.menu) end
    messages(notices)
end

return draw
