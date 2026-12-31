-- What is in our way: cars, things that can be moved, walls and fences. It is found with rays at the height of a knee, and people
-- with the game's own search.

local near = {}

local Rays, Apart = 11, 15          -- as Surroundings in Core/Sidestep.h
local Radius, Knee = 0.35, 0.5      -- metres: how wide V is to each side, and how high the rays are above the ground
local Steep = 1.2                   -- more than this up or down for each metre is a wall or a drop
local groups = { { "Vehicle", false }, { "Dynamic", false }, { "Static", true }, { "Terrain", true } } -- and whether it never moves
local search = nil
local lonely = false                 -- whether we cannot find out who is near

-- How far one gets from one point to the next, from 0 to 1, and what is there. Adds the places where something is to hits.
local function leg(from, to, dx, dy, hits)
    local queries, best, what = Game.GetSpatialQueriesSystem(), 1, nil
    local length = math.sqrt((to.x - from.x) ^ 2 + (to.y - from.y) ^ 2)
    for side = -1, 1, 2 do
        local sx, sy = dy * Radius * side, -dx * Radius * side
        local nearest, place = 1, nil
        local a = Vector4.new(from.x + sx, from.y + sy, from.z + Knee, 1)
        local b = Vector4.new(to.x + sx, to.y + sy, to.z + Knee, 1)
        for _, group in ipairs(groups) do
            local hit, result = queries:SyncRaycastByCollisionGroup(a, b, group[1], group[2], false)
            if hit then
                local far = math.sqrt((result.position.x - a.x) ^ 2 + (result.position.y - a.y) ^ 2) / length
                if far < nearest then nearest, place = far, { result.position.x, result.position.y, from.z } end
                if far < best then best, what = far, group[1] end
            end
        end
        if place then hits[#hits + 1] = place end
    end
    return best, what
end

-- The part of the way that is free in one direction. It follows the ground in four steps, so that slopes and stairs are no walls.
local function free_part(ground, at, heading, metres, hits)
    local step, dx, dy = metres / 4, math.sin(math.rad(heading)), math.cos(math.rad(heading))
    local from = { x = at[1], y = at[2], z = at[3] }
    for i = 1, 4 do
        local to = { x = from.x + dx * step, y = from.y + dy * step }
        to.z = ground(to.x, to.y, from.z, math.max(1, Steep * step), math.max(1.5, Steep * step))
        local drop = to.z == nil
        if drop then to.z = from.z end
        local part, what = leg(from, to, dx, dy, hits)
        if part < 1 then return (i - 1 + part) / 4, what end
        if drop then
            hits[#hits + 1] = { from.x + dx * step / 2, from.y + dy * step / 2, from.z }
            return (i - 1) / 4, "a drop"
        end
        from = to
    end
    return 1
end

-- Who is near, and where. The plugin works out from two looks how they move.
local function people(range)
    local all = {}
    for _, someone in ipairs(Game.GetPlayer():GetNPCsAroundObject(range)) do
        local p = someone:GetWorldPosition()
        all[#all + 1] = { id = tostring(someone:GetEntityID().hash), at = { p.x, p.y, p.z } }
    end
    return all
end

-- Begins to look around. question: from the plugin. at: where the player is. ground: a function that finds the ground's height.
function near.ask(question, at, ground)
    search = { question = question, at = at, ground = ground, free = {}, hits = {} }
end

function near.forget() search = nil end

-- Call in each frame: it looks in one direction each time. Returns what there is once it is done. Cyber Engine Tweaks has no
-- coroutines, so the search keeps its own place.
function near.look()
    local s = search
    if not s then return end
    local i = #s.free + 1
    local part, what = free_part(s.ground, s.at, s.question.heading + (i - 1 - (Rays - 1) / 2) * Apart, s.question.reach, s.hits)
    s.free[i] = part
    if i == (Rays + 1) / 2 then s.what = what end
    if i < Rays then return end
    search = nil
    local found = { free = s.free, hits = s.hits, what = s.what }
    if not lonely then
        local good, all = pcall(people, s.question.range)
        if good then found.people = all else
            lonely = true
            print("CyberRun: cannot see people: " .. tostring(all))
        end
    end
    return found
end

return near
