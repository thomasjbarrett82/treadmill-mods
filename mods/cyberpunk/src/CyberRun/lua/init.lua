-- CyberRun: the part that runs in Cyber Engine Tweaks. In each frame it tells the plugin (CyberRun.dll) about the game, and
-- does and shows what the plugin answers. All decisions are made in the plugin.

local world = require("game")
local draw = require("draw")

local ready = false   -- the plugin is there and nothing has gone wrong
local overlay = false -- Cyber Engine Tweaks has the keyboard
local shown = {}      -- what to draw
local notices = {}    -- { text, how long it is still shown }
local problem = nil

local function notice(text)
    notices[#notices + 1] = { text = text, left = 7 }
end

local function stop(why)
    ready = false
    shown = {}
    problem = why
    notice("CyberRun: " .. why)
    print("CyberRun: " .. why)
    pcall(world.letGo)
end

registerForEvent("onInit", function()
    if Game.CyberRun_Tick then
        world.watchCamera()
        local good, why = pcall(world.stayUp)
        if not good then print("CyberRun: cars can knock you over: " .. tostring(why)) end
        ready = true
    else
        stop("the plugin CyberRun.dll is not loaded. Look in red4ext\\logs")
    end
end)

registerForEvent("onUpdate", function(elapsed)
    for i = #notices, 1, -1 do
        notices[i].left = notices[i].left - elapsed
        if notices[i].left <= 0 then table.remove(notices, i) end
    end
    if not ready then return end

    local good, answer = pcall(function()
        local state = world.look(elapsed)
        state.overlay = overlay
        local orders = json.decode(Game.CyberRun_Tick(json.encode(state)))
        world.obey(orders, state)
        return orders
    end)
    if not good then stop("error in the script: " .. tostring(answer)) return end
    shown = answer
    for _, text in ipairs(answer.notices or {}) do notice(text) end
end)

registerForEvent("onDraw", function()
    -- An error here would come back in every frame.
    if draw.broken then return end
    local good, why = pcall(draw.all, shown, notices)
    if not good then
        draw.broken = true
        print("CyberRun: cannot draw: " .. tostring(why))
    end
    if overlay and problem then draw.window(problem) end
end)

registerForEvent("onOverlayOpen", function() overlay = true end)
registerForEvent("onOverlayClose", function() overlay = false end)
registerForEvent("onShutdown", function() pcall(world.letGo) end)
