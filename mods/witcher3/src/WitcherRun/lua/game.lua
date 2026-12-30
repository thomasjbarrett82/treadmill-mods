-- What the mod reads from the game and changes in it. Headings are clockwise from north here; the game's yaw goes the other way.

local way = require("way")
local near = require("near")

local world = {}

-- Everyone is friendly to this group. The game made it for a quest in which Geralt walks with a guide whom nothing may attack.
local Friends, Priority = "q104_avallach_friendly_to_all", "AGP_Axii"
local Channel = "AIC_Cheat"

local player = nil                  -- the one we have changed
local reloaded = false
local stick = nil                   -- { x, y } that the game gets instead of the left stick or W, A, S and D
local own = { 0, 0 }                -- what the player does with them
local reading = false
local rate, rateId = 1, nil         -- our change to the speed of the animations
local running = nil                 -- the player's own "walk" switch, while we use it
local sprinting = false
local friendly, unhurt = false, false
local view = nil
local wantGround, wantPlaces, path, pathId = false, false, nil, 0
local seeId, seeMissing = 0, 0
local surroundings, blind = nil, false -- what is near, until the plugin has it; and whether we cannot find out
local sinceRest, sincePins, pin = 0, 1, nil
local saved = nil                   -- goes with each saved game: what of ours is in it

local function game() return w3.global("theGame") end
local function list(v) return { v.X, v.Y, v.Z } end
local function vector(p) return { X = p[1], Y = p[2], Z = p[3], W = 1 } end

local function land() return w3.world.path():lower():match("([^\\/]+)%.w2w$") or "" end

-- How high the ground is, or nil. The first thing below a point somewhat above it: more than a step.
local function ground(x, y, z)
    local hit, at = w3.world.trace({ X = x, Y = y, Z = z + 3 }, { X = x, Y = y, Z = z - 8 })
    return hit and at.Z or nil
end

local function heights(at, heading)
    local dx, dy, z = math.sin(math.rad(heading)), math.cos(math.rad(heading)), at.Z
    local all = {}
    for i = 0, 2 do
        z = ground(at.X + dx * 10 * i, at.Y + dy * 10 * i, z)
        if z == nil then return nil end
        all[#all + 1] = z
    end
    return all
end

-- The waypoint that the player has set on the map, if it is in this land. The map does not say how high it is.
local function marker()
    local here = nil
    for _, p in ipairs(w3.quest.pins()) do
        if p.type == 0 then
            here = here or game():GetCommonMapManager():GetAreaFromWorldPath(w3.world.path(), true)
            if p.area == here then return { p.x, p.y, 0 } end
        end
    end
end

-- The signposts and harbours of this land, named as on the map, and where fast travel arrives.
local function places()
    local all = {}
    local pins = game():GetCommonMapManager():GetEntityMapPins(w3.world.path())
    for i = 1, #pins do
        local p = pins[i]
        if p.entityType == "RoadSign" or p.entityType == "Harbor" then
            local tag, at, heading = tostring(p.entityName), p.fastTravelTeleportWayPointPosition, -p.fastTravelTeleportWayPointRotation.Yaw
            if at.X == 0 and at.Y == 0 then at, heading = p.entityPosition, 0 end
            local name = w3.call("GetLocStringByKeyExt", ("map_location_" .. tag):lower())
            if not name or name == "" then name = tag:gsub("_", " ") end
            all[#all + 1] = { name = name, at = list(at), heading = heading }
        end
    end
    return all
end

local function input(name)
    reading = true
    local good, value = pcall(function() return w3.global("theInput"):GetActionValue(name) end)
    reading = false
    return good and value or 0
end

local function setRate(to)
    if to == rate then return end
    if to == 1 then
        if rateId then player:ResetAnimationSpeedMultiplier(rateId) end
        rateId = nil
    else
        rateId = player:SetAnimationSpeedMultiplier(to, rateId or -1)
    end
    rate = to
end

-- Walks, runs or sprints. Without go, the player has the normal controls.
local function setGo(go, camera)
    if not go then
        stick = nil
        setRate(1)
        if sprinting then player:SetSprintToggle(false) end
        if running ~= nil then player:SetWalkToggle(running) end
        sprinting, running = false, nil
        return
    end
    -- Relative to the camera, as a real stick is. Without a heading the player's own keys say which way.
    local x, y = 0, 1
    if go.heading then
        local aside = math.rad(go.heading - camera)
        x, y = math.sin(aside), math.cos(aside)
    else
        local length = math.sqrt(own[1] ^ 2 + own[2] ^ 2)
        if length > 0.2 then x, y = own[1] / length, own[2] / length end
    end
    -- The game runs from 0.5 to 0.7 of the way, as set in its options.
    local far = go.kind == "walk" and 0.45 or 1
    stick = { x * far, y * far }
    if go.kind ~= "walk" then
        if running == nil then running = player:GetIsWalkToggled() end
        if player:GetIsWalkToggled() then player:SetWalkToggle(false) end
    end
    -- The game switches this off by itself now and then.
    if go.kind == "sprint" then player:SetSprintToggle(true) elseif sprinting then player:SetSprintToggle(false) end
    sprinting = go.kind == "sprint"
    setRate(go.rate)
end

local function setFriendly(on)
    if on == friendly then return end
    if on then player:SetTemporaryAttitudeGroup(Friends, Priority) else player:ResetTemporaryAttitudeGroup(Priority) end
    friendly, saved.friendly = on, on or nil
end

local function setUnhurt(on)
    if on == unhurt then return end
    player:SetImmortalityMode(on and "AIM_Invulnerable" or "AIM_None", Channel, false)
    unhurt, saved.unhurt = on, on or nil
end

-- How near to a point the view from the eyes gets before something blocks it. 0: nothing does.
local function missing(at, p)
    local hit, stop = w3.world.trace({ X = at.X, Y = at.Y, Z = at.Z + 1.7 }, vector(p))
    if not hit then return 0 end
    return math.sqrt((p[1] - stop.X) ^ 2 + (p[2] - stop.Y) ^ 2 + (p[3] - stop.Z) ^ 2)
end

-- Hooks into the game. TW3SE takes them out with the mod.
function world.begin()
    saved = w3.saved()
    w3.on_load(function() reloaded = true end)
    w3.hook("CInputManager", "GetActionValue", function(_, args)
        if not stick or reading then return end
        if args[1] == "GI_AxisLeftX" then return stick[1] end
        if args[1] == "GI_AxisLeftY" then return stick[2] end
    end)
    -- After the game has decided where the camera should point. While the player moves it, the game does not listen.
    w3.hook("CR4Player", "OnGameCameraPostTick", function(_, _, orig)
        local answer = orig()
        if view then
            local turn = game():GetGameCamera():GetActivePivotRotationController()
            turn:SetDesiredHeading(-view.heading, 1)
            if view.up then turn:SetDesiredPitch(view.up, 1) end
        end
        return answer
    end)
end

local function forget()
    stick, rate, rateId, running, sprinting, friendly, unhurt, view = nil, 1, nil, nil, false, false, false, nil
    wantGround, wantPlaces, path, sincePins, pin = false, false, nil, 1, nil
    surroundings = nil
    way.forget()
    near.forget()
end

local Moves = { Exploration = true, CombatSteel = true, CombatSilver = true, CombatFists = true }

-- Everything the plugin wants to know.
function world.look(elapsed)
    local now = w3.player()
    if reloaded or now ~= player or not now then
        -- Another Geralt, or Ciri: what we had changed went with the old one.
        forget()
        player = now
        local first = not reloaded
        reloaded = false
        if now then
            -- Unless the game was saved meanwhile.
            if saved.friendly then player:ResetTemporaryAttitudeGroup(Priority) end
            if saved.unhurt then player:SetImmortalityMode("AIM_None", Channel, false) end
            saved.friendly, saved.unhurt = nil, nil
        end
        if not now or not first then return { dt = elapsed, loaded = false } end
    end

    local g = game()
    local state = { dt = elapsed, loaded = true, world = land(), rate = rate }
    state.paused = g:IsPaused() or g:GetGuiManager():IsAnyMenu() or g:IsLoadingScreenVideoPlaying()
    local at = player:GetWorldPosition()
    state.at = list(at)
    state.heading = -player:GetHeading()
    state.camera = -w3.camera.heading()
    state.canMove = Moves[player:GetCurrentStateName()] == true and player:IsAlive() and player:GetIsMovable() and not player:IsUsingHorse(false) and not player:IsUsingVehicle()
        and not g:IsDialogOrCutscenePlaying() and not g:IsCurrentlyPlayingNonGameplayScene() and not g:IsFading() and not g:IsBlackscreen()
    state.sprinting = player:GetIsSprinting()
    state.hour = w3.call("GameTimeHours", g:GetGameTime())
    own = { input("GI_AxisLeftX"), input("GI_AxisLeftY") }
    state.looked = math.abs(input("GI_MouseDampX")) + math.abs(input("GI_MouseDampY")) > 0.05 or math.abs(input("GI_AxisRightX")) + math.abs(input("GI_AxisRightY")) > 0.25

    sincePins = sincePins + elapsed
    if sincePins > 0.5 then sincePins, pin = 0, marker() end
    state.marker = pin
    if wantPlaces then state.places = places() end
    if wantGround then state.ground = heights(at, state.heading) end
    local found, id = way.look()
    if found then path, pathId = found, id end
    state.path, state.pathId = path, pathId
    path = nil
    state.around, surroundings = surroundings, nil
    state.seeId, state.seeMissing = seeId, seeMissing
    return state
end

-- Does what the plugin says.
function world.obey(orders, state)
    if not state.loaded then return end
    setGo(orders.go, state.camera)
    view = orders.view
    -- In the game's menus nothing happens, and it may be saving.
    if state.paused then return end
    setFriendly(orders.friendly)
    setUnhurt(orders.unhurt)
    wantGround, wantPlaces = orders.wantGround, orders.wantPlaces

    sinceRest = sinceRest + state.dt
    if orders.rested and sinceRest > 0.25 then
        sinceRest = 0
        local _, most = w3.stats.get("stamina")
        w3.stats.set("stamina", most)
    end
    if orders.jump then player:TeleportWithRotation(vector(orders.jump.at), { Pitch = 0, Yaw = -orders.jump.heading, Roll = 0 }) end
    if orders.pathTo then way.ask(orders.pathId, state.at, orders.pathTo) end
    if orders.feel and not blind then
        -- Without this the mod still walks, so an error here must not stop it.
        local good, found = pcall(near.look, orders.feel, player, state.at)
        if good then surroundings = found else
            blind = true
            print("WitcherRun: cannot see what is in the way: " .. tostring(found))
        end
    end
    if orders.see then seeId, seeMissing = orders.seeId, missing(player:GetWorldPosition(), orders.see) end
    if orders.hour then w3.time.set(orders.hour, 0) end
    if orders.weather == "" then w3.weather.random(10) elseif orders.weather then w3.weather.set(orders.weather, 10) end
end

-- Undoes everything.
function world.letGo()
    stick, view = nil, nil
    way.forget()
    if not player or not w3.valid(player) or w3.player() ~= player then return end
    setGo(nil)
    setFriendly(false)
    setUnhurt(false)
end

return world
