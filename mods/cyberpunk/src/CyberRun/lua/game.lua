-- What the mod reads from the game and changes in it. Headings are clockwise from north here; the game's yaw goes the other way.

local near = require("near")
local world = {}

local Source = "CyberRun"
local modifier, added = nil, 0     -- our change to the top speed
local unseen, unhurt = false, false
local wantGround, path, pathId = false, nil, 0
local sinceRest = 0
local wasLoaded = false
local turnedCamera, looked = false, false
local seeId, seeMissing = 0, 0
local blind = false                -- whether we cannot find out what is in the way

local function list(v) return { v.x, v.y, v.z } end
local function vector(p) return Vector4.new(p[1], p[2], p[3], 1) end

local function flag(name, field)
    local def = Game.GetAllBlackboardDefs()[name]
    local board = Game.GetBlackboardSystem():Get(def)
    return board ~= nil and board:GetBool(def[field])
end

local function loaded(player)
    return player ~= nil and player:IsAttached() and not Game.GetSystemRequestsHandler():IsPreGame()
end

-- How high the ground is, or nil. The first thing below a point somewhat above it: more than a kerb or a stair.
local function ground(x, y, z, above, below)
    local best = nil
    for _, group in ipairs({ "Static", "Terrain" }) do
        local hit, result = Game.GetSpatialQueriesSystem():SyncRaycastByCollisionGroup(Vector4.new(x, y, z + (above or 3), 1), Vector4.new(x, y, z - (below or 8), 1), group, true, false)
        if hit and (best == nil or result.position.z > best) then best = result.position.z end
    end
    return best
end

local function heights(at, heading)
    local dx, dy, z = math.sin(math.rad(heading)), math.cos(math.rad(heading)), at.z
    local all = {}
    for i = 0, 2 do
        z = ground(at.x + dx * 10 * i, at.y + dy * 10 * i, z)
        if z == nil then return nil end
        all[#all + 1] = z
    end
    return all
end

local function marker()
    local mappins = Game.GetMappinSystem()
    local pin = mappins:GetMappin(mappins:GetManuallyTrackedMappinID())
    return pin and list(pin:GetWorldPosition()) or nil
end

local function setSpeed(player, add)
    if add == added and (modifier ~= nil or add == 0) then return end
    local stats, id = Game.GetStatsSystem(), player:GetEntityID()
    if modifier ~= nil then stats:RemoveModifier(id, modifier) end
    modifier, added = nil, 0
    if add ~= 0 then
        modifier = RPGManager.CreateStatModifier(gamedataStatType.MaxSpeed, gameStatModifierType.Additive, add)
        stats:AddModifier(id, modifier)
        added = add
    end
end

local function setUnseen(player, on)
    if on == unseen then return end
    player:SetInvisible(on)
    unseen = on
end

local function setUnhurt(player, on)
    if on == unhurt then return end
    local gods, id = Game.GetGodModeSystem(), player:GetEntityID()
    if on then gods:AddGodMode(id, gameGodModeType.Invulnerable, Source) else gods:RemoveGodMode(id, gameGodModeType.Invulnerable, Source) end
    unhurt = on
end

-- Turns the eyes: degrees to the right and up from where the body faces. Again in every frame, in case the game puts them back.
local function setLook(player, side, up)
    local aside = side ~= 0 or up ~= 0
    if not aside and not turnedCamera then return end
    player:GetFPPCameraComponent():SetLocalOrientation(EulerAngles.new(0, up, -side):ToQuat())
    turnedCamera = aside
end

-- How near to a point the view from the eyes gets before something blocks it. 0: nothing does.
local function missing(at, p)
    local far = 0
    for _, group in ipairs({ "Static", "Terrain" }) do
        local hit, result = Game.GetSpatialQueriesSystem():SyncRaycastByCollisionGroup(Vector4.new(at.x, at.y, at.z + 1.7, 1), vector(p), group, true, false)
        if hit then
            local dx, dy, dz = p[1] - result.position.x, p[2] - result.position.y, p[3] - result.position.z
            far = math.max(far, math.sqrt(dx * dx + dy * dy + dz * dz))
        end
    end
    return far
end

-- Notices when the player moves the camera up or down. The plugin moves the mouse sideways only.
function world.watchCamera()
    Observe("PlayerPuppet", "OnAction", function(_, action)
        local name = Game.NameToString(ListenerAction.GetName(action))
        if name == "CameraMouseY" and math.abs(ListenerAction.GetValue(action)) > 0.01 then looked = true end
        if name == "CameraY" and math.abs(ListenerAction.GetValue(action)) > 0.2 then looked = true end
    end)
end

-- A car that hits the player throws them over, even if nothing can hurt them. Not while that is so because of us.
function world.stayUp()
    Override("PlayerPuppet", "OnCarHitPlayer", function(_, event, wrapped)
        if unhurt then return false end
        return wrapped(event)
    end)
end

-- Everything the plugin wants to know.
function world.look(elapsed)
    local player = Game.GetPlayer()
    local state = { dt = elapsed, loaded = loaded(player) }
    if state.loaded ~= wasLoaded then
        -- Another player: what we had changed went with the old one.
        wasLoaded = state.loaded
        modifier, added, unseen, unhurt, wantGround, path = nil, 0, false, false, false, nil
        turnedCamera, looked = false, false
        near.forget()
        if state.loaded then
            player:RegisterInputListener(player, "CameraMouseY")
            player:RegisterInputListener(player, "CameraY")
        end
        -- Unless the game was saved meanwhile.
        if state.loaded then Game.GetGodModeSystem():RemoveGodMode(player:GetEntityID(), gameGodModeType.Invulnerable, Source) end
    end
    if not state.loaded then return state end

    state.paused = flag("UI_System", "IsInMenu") or flag("PhotoMode", "IsActive") or Game.GetTimeSystem():IsPausedState()
    local at, forward = player:GetWorldPosition(), player:GetWorldForward()
    state.at = list(at)
    state.heading = math.deg(math.atan2(forward.x, forward.y))

    local defs = Game.GetAllBlackboardDefs().PlayerStateMachine
    local body = player:GetPlayerStateMachineBlackboard()
    local moving, scene = body:GetInt(defs.Locomotion), body:GetInt(defs.HighLevel)
    -- Scenes of tier 3 and up, and swimming, have their own ways to move. 8: sitting, leaning and the like.
    state.canMove = scene <= 2 and moving ~= 8 and body:GetInt(defs.Swimming) == 0 and not body:GetBool(defs.MountedToVehicle) and not flag("Braindance", "IsActive")
    state.sprinting = moving == 2
    state.topSpeed = Game.GetStatsSystem():GetStatValue(player:GetEntityID(), gamedataStatType.MaxSpeed)
    state.added = added
    state.hour = Game.GetTimeSystem():GetGameTime():Hours()
    state.marker = marker()
    if wantGround then state.ground = heights(at, state.heading) end
    state.path, state.pathId = path, pathId
    if not blind then
        local good, around = pcall(near.look)
        if good then state.around = around else
            blind = true
            print("CyberRun: cannot see what is in the way: " .. tostring(around))
        end
    end
    state.looked, looked = looked, false
    state.seeId, state.seeMissing = seeId, seeMissing
    local eyes = Game.GetCameraSystem():GetActiveCameraForward()
    state.camera = math.deg(math.atan2(eyes.x, eyes.y))
    path = nil
    return state
end

-- Does what the plugin says.
function world.obey(orders, state)
    if not state.loaded then return end
    local player = Game.GetPlayer()
    setSpeed(player, orders.add)
    setLook(player, orders.lookSide, orders.lookUp)
    -- In the game's menus nothing happens, and it may be saving.
    if state.paused then return end
    setUnseen(player, orders.unseen)
    setUnhurt(player, orders.unhurt)
    wantGround = orders.wantGround

    sinceRest = sinceRest + state.dt
    if orders.rested and sinceRest > 0.25 then
        sinceRest = 0
        Game.GetStatPoolsSystem():RequestSettingStatPoolValue(player:GetEntityID(), gamedataStatPoolType.Stamina, 100, nil, true)
    end
    if orders.jump then
        Game.GetTeleportationFacility():Teleport(player, vector(orders.jump.at), EulerAngles.new(0, 0, -orders.jump.heading))
    end
    if orders.pathTo then
        local way = Game.GetNavigationSystem():CalculatePathOnlyHumanNavmesh(player:GetWorldPosition(), vector(orders.pathTo), NavGenAgentSize.Human, 2)
        path, pathId = {}, orders.pathId
        if way then for _, p in ipairs(way.path) do path[#path + 1] = list(p) end end
    end
    if orders.feel then near.ask(orders.feel, state.at, ground) end
    if orders.see then seeId, seeMissing = orders.seeId, missing(player:GetWorldPosition(), orders.see) end
    if orders.hour then Game.GetTimeSystem():SetGameTimeByHMS(orders.hour, 0, 0) end
    if orders.weather then
        -- Not known to all versions of the game.
        pcall(function()
            local weather = Game.GetWeatherSystem()
            if orders.weather == "" then weather:ResetWeather(true) else weather:SetWeather(orders.weather, 10, 5) end
        end)
    end
end

-- Undoes everything.
function world.letGo()
    local player = Game.GetPlayer()
    if not loaded(player) then return end
    setSpeed(player, 0)
    setLook(player, 0, 0)
    setUnseen(player, false)
    setUnhurt(player, false)
end

return world
