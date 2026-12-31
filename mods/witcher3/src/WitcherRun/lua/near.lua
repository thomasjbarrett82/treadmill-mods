-- What is near us and in our way: people, beasts, and where one cannot walk, such as carts, fences and walls.

local near = {}

local Rays, Apart, Radius = 11, 15, 0.4 -- as Surroundings in Core/Sidestep.h; the radius is that of a walker
local Most, PerFrame = 60, 3            -- people and beasts: in all, and looked at in one frame
local ids, last = {}, 0                 -- a small number for each one we have met
local search = nil

local function size(actor)
    local radius = actor:GetRadius()
    -- Only some have this function. A horse is much longer than it is wide.
    local good, horse = pcall(function() return actor:IsHorse() end)
    if good and horse then radius = math.max(radius, 1) end
    return math.max(0.3, math.min(radius, 2))
end

-- The part of the way that is free, in quarters. It goes on from quarter to quarter, as on stairs the end is much higher or
-- lower than we are, and looks as if it had no ground when asked for from here.
local function free_part(world, at, heading, metres)
    local step = metres / 4
    local dx, dy, slack = math.sin(math.rad(heading)) * step, math.cos(math.rad(heading)) * step, math.max(2, step)
    local from = { X = at[1], Y = at[2], Z = at[3], W = 1 }
    for i = 1, 4 do
        local to = { X = from.X + dx, Y = from.Y + dy, Z = from.Z, W = 1 }
        to.Z = w3.world.nav_z(to, slack, slack)
        if not to.Z or not world:NavigationLineTest(from, to, Radius, false, false, false) then return (i - 1) / 4 end
        from = to
    end
    return 1
end

local function run(question, player, at)
    -- The ground first, as it does not move.
    local world, free = w3.global("theGame"):GetWorld(), {}
    for i = 1, Rays do
        free[i] = free_part(world, at, question.heading + (i - 1 - (Rays - 1) / 2) * Apart, question.reach)
        coroutine.yield("ground")
    end

    -- The game's own search. That of TW3SE goes through everything that is loaded.
    local found, actors = w3.call("GetActorsInRange", player, question.range, Most, "", true), {}
    for i = 1, #found do actors[i] = found[i] end -- as the game's array may not last
    coroutine.yield("search")

    local walkers = {}
    for i, actor in ipairs(actors) do
        if actor ~= player and w3.valid(actor) then
            local key, p = w3.addr(actor), actor:GetWorldPosition()
            if not ids[key] then last = last + 1 ids[key] = last end
            local walker = { ids[key], p.X, p.Y, p.Z, size(actor) }
            -- Without it the plugin works it out from two looks.
            local good, v = pcall(function() return actor:GetMovingAgentComponent():GetVelocity() end)
            if good and v then walker[6], walker[7] = v.X, v.Y end
            walkers[#walkers + 1] = walker
        end
        if i % PerFrame == 0 then coroutine.yield("people") end
    end
    return { walkers = walkers, free = free }
end

-- Begins to look around. question: from the plugin. at: where the player is.
function near.ask(question, player, at)
    search = { thread = coroutine.create(function() return run(question, player, at) end), slowest = 0, what = "", part = "people" }
end

function near.forget() ids, last, search = {}, 0, nil end

-- Call in each frame: it does a little each time, as all at once makes the game stutter. Returns what there is once it is done.
function near.look()
    if not search then return end
    local began = w3.time()
    local good, found = coroutine.resume(search.thread)
    if not good then
        search = nil
        error(found, 0)
    end
    local done = coroutine.status(search.thread) == "dead"
    local took = (w3.time() - began) * 1000
    if took > search.slowest then search.slowest, search.what = took, done and "people" or found end
    if not done then return end
    found.slowest, found.what = search.slowest, search.what
    search = nil
    return found
end

return near
