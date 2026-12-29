-- A little of Cyberpunk 2077 and of Cyber Engine Tweaks: enough for the mod's script to run in the tests. Unknown functions and
-- fields are errors, so the script cannot use something that is not here.

local function strict(name, t)
    return setmetatable(t, { __index = function(_, key) error("no " .. name .. "." .. tostring(key), 2) end })
end

Vector4 = strict("Vector4", { new = function(x, y, z, w) return strict("vector", { x = x, y = y, z = z, w = w }) end })
EulerAngles = strict("EulerAngles", { new = function(roll, pitch, yaw) return strict("angles", { roll = roll, pitch = pitch, yaw = yaw, ToQuat = function(a) return { yaw = a.yaw, pitch = a.pitch } end }) end })
gamedataStatType = strict("stats", { MaxSpeed = "MaxSpeed" })
gamedataStatPoolType = strict("pools", { Stamina = "Stamina" })
gameStatModifierType = strict("modifiers", { Additive = "Additive" })
gameGodModeType = strict("gods", { Invulnerable = "Invulnerable" })
NavGenAgentSize = strict("sizes", { Human = "Human" })
RPGManager = strict("RPGManager", { CreateStatModifier = function(stat, kind, value)
    assert(stat == "MaxSpeed" and kind == "Additive")
    return { value = value }
end })

-- The tests read and change this.
fake = {
    x = 0, y = 0, z = 0, yaw = 0, speed = 0, own = 3.5, slope = 0, floor = 0, real = 1, perCount = 0.02,
    preGame = false, menu = false, scene = 1, workspot = false, sprintSwitch = false, sprinting = false, wall = nil, pin = nil,
    modifiers = {}, invisible = false, god = false, stamina = 50, weather = "", hour = 8, jumps = 0, paths = 0, falls = false,
    forward = false, sprint = false, turn = {}, printed = "", drawn = {},
    lookYaw = 0, lookPitch = 0, followsCamera = false, blocked = false, listens = {},
}

local function heightAt(x, y) return fake.floor + y * fake.slope end

function fake.step(dt)
    local shift = fake.sprint and fake.forward
    if fake.sprintSwitch then
        if shift and not fake.sprintWas then fake.sprinting = not fake.sprinting end
    else
        fake.sprinting = shift
    end
    fake.sprintWas = shift
    if not fake.forward then fake.sprinting = false end
    -- The mouse shows two frames later.
    fake.yaw = fake.yaw - (table.remove(fake.turn, 1) or 0) * fake.perCount
    local wanted = fake.forward and fake.top() * fake.real or 0
    fake.speed = fake.speed + math.max(-10 * dt, math.min(10 * dt, wanted - fake.speed))
    local yaw = math.rad(fake.yaw + (fake.followsCamera and fake.lookYaw or 0))
    local x, y = fake.x - math.sin(yaw) * fake.speed * dt, fake.y + math.cos(yaw) * fake.speed * dt
    if fake.wall and y > fake.wall and math.abs(x) < 3 then y = fake.y end
    fake.x, fake.y = x, y
    if fake.falls then fake.z = fake.z - 5 * dt else fake.z = heightAt(x, y) end
end

function fake.top()
    local all = fake.own + (fake.sprinting and 2.6 or 0)
    for m in pairs(fake.modifiers) do all = all + m.value end
    return math.max(0, all)
end

local id = {}
local boards = { UI_System = { IsInMenu = function() return fake.menu end }, PhotoMode = { IsActive = function() return false end }, Braindance = { IsActive = function() return false end } }
local body = {
    Locomotion = function() return fake.workspot and 8 or fake.sprinting and 2 or 0 end, HighLevel = function() return fake.scene end,
    Swimming = function() return 0 end, MountedToVehicle = function() return false end,
}
local function board(fields)
    return strict("board", { GetBool = function(_, f) return fields[f]() == true end, GetInt = function(_, f) return fields[f]() end })
end
local function names(fields)
    local all = {}
    for k in pairs(fields) do all[k] = k end
    return strict("definitions", all)
end
local defs = { PlayerStateMachine = names(body) }
for name, fields in pairs(boards) do defs[name] = names(fields); defs[name].board = fields end
defs = strict("blackboards", defs)

local player = strict("player", {
    IsAttached = function() return true end,
    GetEntityID = function() return id end,
    GetWorldPosition = function() return Vector4.new(fake.x, fake.y, fake.z, 1) end,
    GetWorldForward = function() return Vector4.new(-math.sin(math.rad(fake.yaw)), math.cos(math.rad(fake.yaw)), 0, 0) end,
    GetPlayerStateMachineBlackboard = function() return board(body) end,
    GetFPPCameraComponent = function() return strict("camera", { SetLocalOrientation = function(_, q) fake.lookYaw, fake.lookPitch = q.yaw, q.pitch end }) end,
    RegisterInputListener = function(_, who, name) fake.listens[name] = true end,
    SetInvisible = function(_, on) fake.invisible = on end,
})

local function system(name, t) return function() return strict(name, t) end end

Game = strict("Game", {
    CyberRun_Tick = CyberRun_Tick,
    NameToString = function(name) return name.value end,
    GetPlayer = function() if fake.preGame then return nil end return player end,
    GetSystemRequestsHandler = system("requests", { IsPreGame = function() return fake.preGame end }),
    GetAllBlackboardDefs = function() return defs end,
    GetBlackboardSystem = system("blackboards", { Get = function(_, def) return board(def.board) end }),
    GetTimeSystem = system("time", {
        IsPausedState = function() return false end,
        GetGameTime = function() return strict("time", { Hours = function() return fake.hour end }) end,
        SetGameTimeByHMS = function(_, h) fake.hour = h end,
    }),
    GetSpatialQueriesSystem = system("queries", { SyncRaycastByCollisionGroup = function(_, from, to, group, static, dynamic)
        assert(static == true and dynamic == false)
        if math.abs(from.x - to.x) > 0.01 or math.abs(from.y - to.y) > 0.01 then return fake.blocked, { position = from } end -- a look at something
        local z = heightAt(from.x, from.y)
        return group == "Static" and from.z >= z and to.z <= z, { position = { x = from.x, y = from.y, z = z } }
    end }),
    GetMappinSystem = system("mappins", {
        GetManuallyTrackedMappinID = function() return "pin" end,
        GetMappin = function() return fake.pin and { GetWorldPosition = function() return Vector4.new(fake.pin[1], fake.pin[2], 0, 1) end } end,
    }),
    GetStatsSystem = system("stats", {
        GetStatValue = function(_, who, stat) assert(who == id and stat == "MaxSpeed") return fake.top() end,
        AddModifier = function(_, who, m) assert(who == id) fake.modifiers[m] = true return true end,
        RemoveModifier = function(_, who, m) assert(fake.modifiers[m], "that modifier is not there") fake.modifiers[m] = nil return true end,
    }),
    GetStatPoolsSystem = system("pools", { RequestSettingStatPoolValue = function(_, who, pool, value, _, percent) assert(who == id and pool == "Stamina" and percent) fake.stamina = value end }),
    GetGodModeSystem = system("gods", {
        AddGodMode = function(_, who, kind, source) assert(who == id and kind and source == "CyberRun") fake.god = true end,
        RemoveGodMode = function(_, who, kind, source) assert(who == id and kind and source == "CyberRun") fake.god = false end,
    }),
    GetTeleportationFacility = system("teleport", { Teleport = function(_, who, at, angles)
        assert(who == player)
        fake.x, fake.y, fake.z, fake.yaw, fake.jumps, fake.speed = at.x, at.y, at.z, angles.yaw, fake.jumps + 1, 0
        fake.floor = at.z - at.y * fake.slope
        if fake.jumps > 2 then fake.falls = false end
    end }),
    GetNavigationSystem = system("navigation", { CalculatePathOnlyHumanNavmesh = function(_, from, to, size, tolerance)
        assert(size == "Human" and tolerance > 0)
        fake.paths = fake.paths + 1
        return { path = { from, Vector4.new(from.x + 6, from.y, from.z, 1), Vector4.new(from.x + 6, to.y, to.z, 1), to } }
    end }),
    GetCameraSystem = system("camera", {
        GetActiveCameraForward = function() local yaw = math.rad(fake.yaw + fake.lookYaw) return Vector4.new(-math.sin(yaw), math.cos(yaw), 0, 0) end,
        ProjectPoint = function() return Vector4.new(0.1, -0.2, 0, 1) end,
    }),
    GetWeatherSystem = system("weather", { SetWeather = function(_, w) fake.weather = w end, ResetWeather = function() fake.weather = "" end }),
})

local list = {}
ImGui = strict("ImGui", {
    GetBackgroundDrawList = function() return list end,
    GetColorU32 = function(r, g, b, a) assert(r and g and b and a) return 1 end,
    GetFontSize = function() return 18 end,
    CalcTextSize = function(text) assert(type(text) == "string") return #text * 9, 18 end,
    ImDrawListAddText = function(l, size, x, y, colour, text) assert(l == list and size and x and y and colour) fake.drawn[#fake.drawn + 1] = text end,
    ImDrawListAddRectFilled = function(l, a, b, c, d, colour) assert(l == list and a < c and b < d and colour) end,
    ImDrawListAddCircleFilled = function(l, x, y, r, colour) assert(l == list and x and y and r and colour) fake.dots = (fake.dots or 0) + 1 end,
    Begin = function() return true end, End = function() end, TextWrapped = function() end,
})
function GetDisplayResolution() return 1920, 1080 end
function print(text) fake.printed = fake.printed .. text .. "\n" end

ListenerAction = strict("ListenerAction", { GetName = function(a) return { value = a.name } end, GetValue = function(a) return a.value end })
function Observe(class, name, what)
    assert(class == "PlayerPuppet" and name == "OnAction")
    fake.act = function(action, value) if fake.listens[action] then what(player, { name = action, value = value }) end end
end

events = {}
function registerForEvent(name, what) events[name] = what end
