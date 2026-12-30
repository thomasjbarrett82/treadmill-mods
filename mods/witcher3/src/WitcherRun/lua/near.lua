-- What is near us and in our way: people, beasts, and where one cannot walk, such as carts, fences and walls.

local near = {}

local Rays, Apart, Radius = 11, 15, 0.4 -- as Surroundings in Core/Sidestep.h; the radius is that of a walker
local ids, last = {}, 0                 -- a small number for each one we have met

local function walkable(world, at, heading, metres)
    local x, y = at[1] + math.sin(math.rad(heading)) * metres, at[2] + math.cos(math.rad(heading)) * metres
    local z = w3.world.nav_z({ X = x, Y = y, Z = at[3] }, 2, 2)
    if not z then return false end
    return world:NavigationLineTest({ X = at[1], Y = at[2], Z = at[3], W = 1 }, { X = x, Y = y, Z = z, W = 1 }, Radius, false, false, false)
end

local function size(actor)
    local radius = actor:GetRadius()
    -- Only some have this function. A horse is much longer than it is wide.
    local good, horse = pcall(function() return actor:IsHorse() end)
    if good and horse then radius = math.max(radius, 1) end
    return math.max(0.3, math.min(radius, 2))
end

-- question: from the plugin. at: where the player is.
function near.look(question, player, at)
    local walkers = {}
    for _, actor in ipairs(w3.near(question.range, "CActor")) do
        if actor ~= player and actor:IsAlive() then
            local key, p = w3.addr(actor), actor:GetWorldPosition()
            if not ids[key] then last = last + 1 ids[key] = last end
            walkers[#walkers + 1] = { ids[key], p.X, p.Y, p.Z, size(actor) }
        end
    end
    local world, free = w3.global("theGame"):GetWorld(), {}
    for i = 1, Rays do
        local heading = question.heading + (i - 1 - (Rays - 1) / 2) * Apart
        free[i] = walkable(world, at, heading, question.reach) and 1 or walkable(world, at, heading, question.reach / 2) and 0.5 or 0
    end
    return { walkers = walkers, free = free }
end

function near.forget() ids, last = {}, 0 end

return near
