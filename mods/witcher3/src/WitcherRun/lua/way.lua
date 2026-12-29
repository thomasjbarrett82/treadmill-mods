-- Finds a way around what is near, such as a fence or a cart, over the game's navigation mesh. The scripts of the game have
-- no function for that, only one that says whether one can walk straight from one point to another. So this looks at the points
-- of a grid around us, a few in each frame.

local way = {}

local Step, Reach = 1.5, 13            -- metres between points, and points to each side
local Radius = 0.4                     -- of a walker
local PerFrame = 40                    -- questions to the game
local search = nil

local function walkable(a, b)
    return w3.global("theGame"):GetWorld():NavigationLineTest({ X = a.x, Y = a.y, Z = a.z, W = 1 }, { X = b.x, Y = b.y, Z = b.z, W = 1 }, Radius, false, false, false)
end

local function run(from, to)
    local asked = 0
    local function count()
        asked = asked + 1
        if asked % PerFrame == 0 then coroutine.yield() end
    end

    local function key(i, j) return i * 1000 + j end
    local points = { [0] = { i = 0, j = 0, x = from[1], y = from[2], z = from[3], cost = 0 } }
    local function far(p) return math.sqrt((p.x - to[1]) ^ 2 + (p.y - to[2]) ^ 2) end
    local function point(i, j, near)
        local known = points[key(i, j)]
        if known ~= nil then return known end
        local p = { i = i, j = j, x = from[1] + i * Step, y = from[2] + j * Step, cost = math.huge }
        count()
        p.z = w3.world.nav_z({ X = p.x, Y = p.y, Z = near.z }, 2, 2)
        points[key(i, j)] = p.z and p or false
        return points[key(i, j)]
    end

    local open, best = { points[0] }, points[0]
    while #open > 0 do
        local pick = 1
        for n = 2, #open do
            if open[n].cost + far(open[n]) < open[pick].cost + far(open[pick]) then pick = n end
        end
        local p = table.remove(open, pick)
        p.done = true
        if far(p) < far(best) then best = p end
        if far(p) < Step then break end
        for di = -1, 1 do
            for dj = -1, 1 do
                local i, j = p.i + di, p.j + dj
                if (di ~= 0 or dj ~= 0) and math.abs(i) <= Reach and math.abs(j) <= Reach then
                    local q = point(i, j, p)
                    local cost = p.cost + Step * math.sqrt(di * di + dj * dj)
                    if q and not q.done and cost < q.cost then
                        count()
                        if walkable(p, q) then
                            if q.cost == math.huge then open[#open + 1] = q end
                            q.cost, q.from = cost, p
                        end
                    end
                end
            end
        end
    end

    -- No way that gets much nearer is no way.
    if far(best) > far(points[0]) - 3 then return {} end
    local all = {}
    local p = best
    while p do
        table.insert(all, 1, { p.x, p.y, p.z })
        p = p.from
    end
    return all
end

-- Begins to look, instead of what it was looking for before.
function way.ask(id, from, to)
    search = { id = id, thread = coroutine.create(function() return run(from, to) end) }
end

function way.forget() search = nil end

-- Call in each frame. Returns the points and the number of the question once it is done; no points if there is no way.
function way.look()
    if not search then return end
    local good, found = coroutine.resume(search.thread)
    if not good then
        search = nil
        error(found, 0)
    end
    if coroutine.status(search.thread) ~= "dead" then return end
    local id = search.id
    search = nil
    return found, id
end

return way
