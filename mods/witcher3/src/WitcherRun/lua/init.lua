-- WitcherRun: the part that runs in TW3SE's Lua. In each frame it tells the plugin (WitcherRun.dll) about the game, and does and
-- shows what the plugin answers. All decisions are made in the plugin.

local json = require("json")
local world = require("game")
local draw = require("draw")

w3.mod{ name = "WitcherRun", version = "1.0", description = "Walk on a treadmill to move Geralt. F7 opens its menu in the game.", tw3se = "1.4.3" }

local ready = false
local shown = {}   -- what to draw
local notices = {} -- { text, how long it is still shown }
local last = w3.time()

local function notice(text)
    notices[#notices + 1] = { text = text, left = 7 }
end

local function stop(why)
    ready = false
    shown = {}
    notice("WitcherRun: " .. why)
    print("WitcherRun: " .. why)
    pcall(world.letGo)
end

if w3.plugin and w3.plugin.WitcherRun_Tick then
    world.begin()
    ready = true
else
    stop("the plugin WitcherRun.dll is not loaded. Look in bin\\x64_dx12\\tw3se\\tw3se.log")
end

w3.on_tick(function()
    local now = w3.time()
    local elapsed = now - last
    last = now
    for i = #notices, 1, -1 do
        notices[i].left = notices[i].left - elapsed
        if notices[i].left <= 0 then table.remove(notices, i) end
    end
    if not ready then return end

    local good, answer = pcall(function()
        local state = world.look(elapsed)
        state.overlay = w3.ui.is_open()
        local orders = json.decode(w3.plugin.WitcherRun_Tick(json.encode(state)))
        world.obey(orders, state)
        return orders
    end)
    if not good then stop("error in the script: " .. tostring(answer)) return end
    shown = answer
    for _, text in ipairs(answer.notices or {}) do notice(text) end
end)

w3.on_draw(function()
    -- An error here would come back in every frame.
    if draw.broken then return end
    local good, why = pcall(draw.all, shown, notices)
    if not good then
        draw.broken = true
        print("WitcherRun: cannot draw: " .. tostring(why))
    end
end)
