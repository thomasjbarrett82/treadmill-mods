-- A little of The Witcher 3 and of TW3SE: enough for the mod's script to run in the tests. Unknown functions and fields are errors,
-- so the script cannot use something that is not here. Each one is as in the game's scripts and in TW3SE's guide.

local function strict(name, t)
    return setmetatable(t, { __index = function(_, key) error("no " .. name .. "." .. tostring(key), 2) end })
end
local function vector(x, y, z) return strict("vector", { X = x, Y = y, Z = z, W = 1 }) end
local function isPosition(p) assert(type(p.X) == "number" and type(p.Y) == "number" and type(p.Z) == "number") return p end

-- The tests read and change this. Yaw: 0 is north, and it grows to the left.
fake = {
    x = 0, y = 0, z = 0, yaw = 0, speed = 0, slope = 0, floor = 0, real = 1, cameraYaw = 0, cameraPitch = -8, stickX = 0, stickY = 0, mouse = 0,
    land = "levels\\novigrad\\novigrad.w2w", area = "AN_NMLandNovigrad",
    mainMenu = false, paused = false, menu = false, scene = false, fading = false, horse = false, dead = false, state = "Exploration", overlay = false,
    walkToggle = false, sprintToggle = false, sprinting = false, wall = nil, pin = nil, blocked = false,
    asks = 0,
    people = {}, -- { x, y, radius, how fast it goes east and north }
    causers = {}, nextCauser = 1, attitude = "player", immortal = "AIM_None", stamina = 50, weather = "", hour = 8,
    jumps = 0, falls = false, printed = "", drawn = {}, dots = 0, clock = 100, asked = 0, broken = false,
    signs = {
        { "crossroads", "RoadSign", 300, 0, 90 }, { "mill", "RoadSign", 300, 900, 0 }, { "Old_harbour", "Harbor", 1200, 900, 180 }, { "a_beast", "MonsterNest", 5, 5, 0 },
    },
}

local hooks, ticks, draws, loads = {}, {}, {}, {}
local Own = { walk = 1.72, run = 4.3, sprint = 7.1 } -- metres per second

function fake.rate()
    local last = 1
    for i = 1, fake.nextCauser do if fake.causers[i] then last = fake.causers[i] end end
    return last
end

-- As the game calls a function that a mod has hooked.
local function called(name, self, orig, ...)
    local args = { ... }
    if not hooks[name] then return orig(self, ...) end
    local original = false
    local function run() original = true return orig(self, table.unpack(args)) end
    local answer = hooks[name](self, args, run)
    if answer ~= nil then return answer end
    if not original then return run() end
end

local function heightAt(x, y) return fake.floor + y * fake.slope end

local input = strict("theInput", {
    GetActionValue = function(self, name)
        return called("CInputManager.GetActionValue", self, function(_, n)
            if n == "GI_AxisLeftX" then return fake.stickX end
            if n == "GI_AxisLeftY" then return fake.stickY end
            if n == "GI_MouseDampX" then return fake.mouse end
            if n == "GI_MouseDampY" or n == "GI_AxisRightX" or n == "GI_AxisRightY" then return 0 end
            error("no action " .. tostring(n))
        end, name)
    end,
})

function fake.step(dt)
    fake.clock = fake.clock + dt
    if fake.mainMenu then return end
    local x, y = input:GetActionValue("GI_AxisLeftX"), input:GetActionValue("GI_AxisLeftY")
    fake.push = math.sqrt(x * x + y * y)
    local gait = nil
    if fake.push > 0.1 and not fake.menu and not fake.paused then
        gait = (fake.push < 0.7 or fake.walkToggle) and "walk" or fake.sprintToggle and "sprint" or "run"
        local wanted = fake.cameraYaw - math.deg(math.atan(x, y))
        local turn = (wanted - fake.yaw + 180) % 360 - 180
        fake.yaw = fake.yaw + math.max(-400 * dt, math.min(400 * dt, turn))
    end
    fake.sprinting = gait == "sprint"
    if not fake.sprinting then fake.sprintToggle = false end
    local wanted = gait and Own[gait] * fake.rate() * fake.real or 0
    fake.speed = fake.speed + math.max(-10 * dt, math.min(10 * dt, wanted - fake.speed))
    local yaw = math.rad(fake.yaw)
    local nx, ny = fake.x - math.sin(yaw) * fake.speed * dt, fake.y + math.cos(yaw) * fake.speed * dt
    if fake.wall and ny > fake.wall and fake.y <= fake.wall and math.abs(nx) < 3 then ny = fake.y end
    -- Nobody gives way, and nobody is pushed.
    fake.touched = false
    for _, p in ipairs(fake.people) do
        p[1], p[2] = p[1] + (p[4] or 0) * dt, p[2] + (p[5] or 0) * dt
        local before, after = math.sqrt((fake.x - p[1]) ^ 2 + (fake.y - p[2]) ^ 2), math.sqrt((nx - p[1]) ^ 2 + (ny - p[2]) ^ 2)
        fake.nearest = math.min(fake.nearest or 1e9, after - p[3] - 0.4)
        if after < p[3] + 0.4 and after < before then nx, ny, fake.touched, fake.touches = fake.x, fake.y, true, (fake.touches or 0) + 1 end
    end
    fake.x, fake.y = nx, ny
    if fake.falls then fake.z = fake.z - 5 * dt else fake.z = heightAt(nx, ny) end
    fake.cameraYaw = fake.cameraYaw + fake.mouse * dt * 60
    -- The camera
    fake.wantedYaw, fake.wantedPitch = nil, nil
    called("CR4Player.OnGameCameraPostTick", {}, function() end)
    if fake.wantedYaw and fake.mouse == 0 then
        fake.cameraYaw = fake.cameraYaw + ((fake.wantedYaw - fake.cameraYaw + 180) % 360 - 180) * math.min(1, dt * 8)
    end
    if fake.wantedPitch then fake.cameraPitch = fake.cameraPitch + (fake.wantedPitch - fake.cameraPitch) * math.min(1, dt * 8) end
end

function fake.look() -- to the right of where he goes
    return (fake.yaw - fake.cameraYaw + 180) % 360 - 180
end

function fake.frame()
    fake.found = nil
    fake.asks = 0 -- slow questions in one frame
    for f in pairs(ticks) do f() end
    fake.mostAsks = math.max(fake.mostAsks or 0, fake.asks)
    fake.drawn, fake.dots = {}, 0
    for f in pairs(draws) do f() end
end

local function newPlayer()
    return strict("player", {
        GetWorldPosition = function() return vector(fake.x, fake.y, fake.z) end,
        GetHeading = function() return fake.yaw end,
        GetCurrentStateName = function() return fake.state end,
        IsAlive = function() return not fake.dead end,
        GetIsMovable = function() return true end,
        IsUsingHorse = function(_, ignore) assert(ignore == false) return fake.horse end,
        IsUsingVehicle = function() return fake.horse end,
        GetIsSprinting = function() return fake.sprinting end,
        SetSprintToggle = function(_, on) assert(type(on) == "boolean") fake.sprintToggle = on end,
        SetWalkToggle = function(_, on) assert(type(on) == "boolean") fake.walkToggle = on end,
        GetIsWalkToggled = function() return fake.walkToggle end,
        SetAnimationSpeedMultiplier = function(_, rate, id)
            assert(rate > 0 and type(id) == "number")
            if fake.causers[id] then fake.causers[id] = nil end
            fake.causers[fake.nextCauser] = rate
            fake.nextCauser = fake.nextCauser + 1
            return fake.nextCauser - 1
        end,
        ResetAnimationSpeedMultiplier = function(_, id) assert(fake.causers[id], "that change is not there") fake.causers[id] = nil end,
        SetTemporaryAttitudeGroup = function(_, group, priority) assert(priority == "AGP_Axii") fake.attitude = group end,
        ResetTemporaryAttitudeGroup = function(_, priority) assert(priority == "AGP_Axii") fake.attitude = "player" end,
        SetImmortalityMode = function(_, mode, channel, scene) assert(channel == "AIC_Cheat" and scene == false) fake.immortal = mode end,
        TeleportWithRotation = function(_, at, angles)
            isPosition(at)
            fake.x, fake.y, fake.z, fake.yaw, fake.cameraYaw, fake.jumps, fake.speed = at.X, at.Y, at.Z, angles.Yaw, angles.Yaw, fake.jumps + 1, 0
            fake.floor = at.Z - at.Y * fake.slope
            if fake.jumps > 2 then fake.falls = false end
        end,
    })
end
local player = newPlayer()

-- As when a saved game is loaded: another Geralt, and what the save holds.
function fake.load(saved)
    player = newPlayer()
    fake.causers, fake.sprintToggle, fake.walkToggle = {}, false, false
    for key in pairs(fake.saved) do fake.saved[key] = nil end
    for key, value in pairs(saved or {}) do fake.saved[key] = value end
    for f in pairs(loads) do f() end
end
fake.saved = {}

local turning = strict("rotation controller", {
    SetDesiredHeading = function(_, yaw, speed) assert(speed) fake.wantedYaw = yaw end,
    SetDesiredPitch = function(_, pitch, speed) assert(speed) fake.wantedPitch = pitch end,
})
local maps = strict("map manager", {
    GetAreaFromWorldPath = function(_, path, sub) assert(path == fake.land and sub == true) return fake.area end,
    GetEntityMapPins = function(_, path)
        assert(path == fake.land)
        fake.asked = fake.asked + 1
        local all = {}
        for i, s in ipairs(fake.signs) do
            all[i] = strict("pin", { entityName = s[1], entityType = s[2], entityPosition = vector(s[3] + 3, s[4], 0), fastTravelTeleportWayPointPosition = vector(s[3], s[4], 0),
                fastTravelTeleportWayPointRotation = strict("angles", { Pitch = 0, Yaw = -s[5], Roll = 0 }) })
        end
        return all
    end,
})
local land = strict("world", {
    NavigationLineTest = function(_, a, b, radius, ignoreObstacles, noEndpointZ, filter)
        isPosition(a) isPosition(b)
        fake.asks = fake.asks + 1
        assert(radius > 0 and ignoreObstacles == false and noEndpointZ == false and filter == false)
        if not fake.wall then return true end
        -- Whether the line crosses the wall.
        if (a.Y > fake.wall) == (b.Y > fake.wall) then return true end
        local x = a.X + (b.X - a.X) * (fake.wall - a.Y) / (b.Y - a.Y)
        return math.abs(x) > 3.4
    end,
})
local game = strict("theGame", {
    IsPaused = function() return fake.paused end,
    IsLoadingScreenVideoPlaying = function() return false end,
    IsDialogOrCutscenePlaying = function() return fake.scene end,
    IsCurrentlyPlayingNonGameplayScene = function() return fake.scene end,
    IsFading = function() return fake.fading end,
    IsBlackscreen = function() return false end,
    GetGuiManager = function() return strict("gui", { IsAnyMenu = function() return fake.menu end }) end,
    GetGameTime = function() return "now" end,
    GetWorld = function() return land end,
    GetCommonMapManager = function() return maps end,
    GetGameCamera = function() return strict("camera", { GetActivePivotRotationController = function() return turning end }) end,
})

print = function(...) fake.printed = fake.printed .. table.concat({ ... }, " ") .. "\n" end

local isActor = {}
local function actorsInRange(center, range, most, tag, alive)
    fake.looks = (fake.looks or 0) + 1
    assert(center == player and range > 0 and most > 0 and tag == "" and alive == true and not fake.noNear, "no search")
    local all = { player }
    for _, p in ipairs(fake.people) do
        p.actor = p.actor or strict("actor", {
            GetRadius = function() return p[3] end,
            GetWorldPosition = function() fake.asks = fake.asks + 1 return vector(p[1], p[2], fake.z) end,
            GetMovingAgentComponent = function() return strict("mover", { GetVelocity = function() return vector(p[4] or 0, p[5] or 0, 0) end }) end,
            IsHorse = p.horse and function() return true end or function() error("no such function") end,
        })
        isActor[p.actor] = true
        if not p.dead and math.sqrt((p[1] - fake.x) ^ 2 + (p[2] - fake.y) ^ 2) < range then all[#all + 1] = p.actor end
    end
    fake.found = all
    -- One of the game's arrays: it has a length and elements, and no more.
    return setmetatable({}, { __len = function() assert(fake.found == all) return #all end, __index = function(_, i) assert(fake.found == all and all[i], "not in the array") return all[i] end })
end

w3 = strict("w3", {
    plugin = strict("plugin", { WitcherRun_Tick = WitcherRun_Tick }),
    mod = function(about) assert(about.name == "WitcherRun" and about.tw3se) end,
    player = function() return not fake.mainMenu and player or nil end,
    addr = function(object) return tostring(object) end,
    valid = function(object) return object == player or isActor[object] == true end,
    global = function(name) return strict("globals", { theGame = game, theInput = input })[name] end,
    call = function(name, ...)
        return strict("functions", {
            GetActorsInRange = actorsInRange,
            GameTimeHours = function(time) assert(time == "now" and not fake.broken, "the game is broken") return fake.hour end,
            GetLocStringByKeyExt = function(key) return key == "map_location_crossroads" and "Crossroads" or key == "map_location_mill" and "The Mill" or "" end,
        })[name](...)
    end,
    hook = function(class, name, f) hooks[class .. "." .. name] = f end,
    on_tick = function(f) ticks[f] = true end,
    on_draw = function(f) draws[f] = true end,
    on_load = function(f) loads[f] = true end,
    saved = function() return fake.saved end,
    screen_size = function() return 1920, 1080 end,
    draw = strict("w3.draw", {
        size = function(text) return #text * 9, 18 end,
        text = function(x, y, colour, text)
            assert(x and y and colour and not text:find("[^\32-\126]"))
            fake.drawn[#fake.drawn + 1] = text
        end,
        rect = function(x, y, w, h, colour) assert(x and y and w > 0 and h > 0 and colour) fake.dots = fake.dots + 1 end,
    }),
    ui = strict("w3.ui", { is_open = function() return fake.overlay end }),
    camera = strict("w3.camera", {
        heading = function() return fake.cameraYaw end,
        pos = function() return vector(fake.x, fake.y - 3, fake.z + 2) end,
        to_screen = function(p) isPosition(p) return 0.4, 0.6 end,
    }),
    world = strict("w3.world", {
        path = function() return fake.land end,
        nav_z = function(p, below, above) isPosition(p) assert(below > 0 and above > 0)
            local z = heightAt(p.X, p.Y)
            return z >= p.Z - below and z <= p.Z + above and z or nil
        end,
        trace = function(a, b)
            isPosition(a) isPosition(b)
            if math.abs(a.X - b.X) > 0.01 or math.abs(a.Y - b.Y) > 0.01 then if fake.blocked then return true, vector(a.X, a.Y, a.Z) end return false end -- a look at something
            local z = heightAt(a.X, a.Y)
            if a.Z >= z and b.Z <= z then return true, vector(a.X, a.Y, z) end
            return false
        end,
    }),
    quest = strict("w3.quest", { pins = function()
        local all = { { id = 1, area = fake.area, x = 9, y = 9, type = 3 }, { id = 2, area = "AN_Skellige", x = 8, y = 8, type = 0 } }
        if fake.pin then all[3] = { id = 3, area = fake.area, x = fake.pin[1], y = fake.pin[2], type = 0 } end
        return all
    end }),
    stats = strict("w3.stats", {
        get = function(name) assert(name == "stamina") return fake.stamina, 100 end,
        set = function(name, value) assert(name == "stamina" and value) fake.stamina = value end,
    }),
    weather = strict("w3.weather", {
        set = function(name, seconds) assert(name:find("^WT_") and seconds) fake.weather = name end,
        random = function(seconds) assert(seconds) fake.weather = "random" end,
    }),
})
rawset(w3, "time", setmetatable({ set = function(h, m) assert(m == 0) fake.hour = h end }, { __call = function() return fake.clock end }))
