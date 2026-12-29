-- JSON, as the plugin speaks it. A table with a first entry is a list.

local json = {}

local names = { ['"'] = '\\"', ["\\"] = "\\\\", ["\n"] = "\\n", ["\r"] = "\\r", ["\t"] = "\\t" }
local function quote(text)
    return '"' .. text:gsub('[%c"\\]', function(c) return names[c] or string.format("\\u%04x", c:byte()) end) .. '"'
end

function json.encode(v)
    local kind = type(v)
    if kind == "string" then return quote(v) end
    if kind == "boolean" then return tostring(v) end
    if kind == "number" then
        if v ~= v or v == math.huge or v == -math.huge then error("a number makes no sense") end
        return string.format(math.type(v) == "integer" and "%d" or "%.10g", v)
    end
    if kind ~= "table" then error("cannot write a " .. kind) end
    local parts = {}
    if v[1] ~= nil or next(v) == nil then
        for i, item in ipairs(v) do parts[i] = json.encode(item) end
        return "[" .. table.concat(parts, ",") .. "]"
    end
    for key, item in pairs(v) do parts[#parts + 1] = quote(key) .. ":" .. json.encode(item) end
    return "{" .. table.concat(parts, ",") .. "}"
end

local escapes = { b = "\b", f = "\f", n = "\n", r = "\r", t = "\t" }
local words = { ["true"] = true, ["false"] = false }

function json.decode(text)
    local at = 1
    local value

    local function skip() at = text:find("[^ \t\r\n]", at) or #text + 1 end
    local function fail() error("bad JSON at " .. at) end

    local function str()
        local parts = {}
        at = at + 1
        while true do
            local stop = text:find('["\\]', at) or fail()
            parts[#parts + 1] = text:sub(at, stop - 1)
            at = stop + 1
            if text:sub(stop, stop) == '"' then return table.concat(parts) end
            local c = text:sub(at, at)
            at = at + 1
            if c == "u" then
                local code = tonumber(text:sub(at, at + 3), 16) or fail()
                at = at + 4
                local low = code >= 0xD800 and code < 0xDC00 and tonumber(text:match("^\\u(%x%x%x%x)", at) or "", 16)
                if low then
                    code = 0x10000 + (code - 0xD800) * 0x400 + (low - 0xDC00)
                    at = at + 6
                end
                parts[#parts + 1] = utf8.char(code)
            else
                parts[#parts + 1] = escapes[c] or c
            end
        end
    end

    -- What stands between the brackets, up to the closing one.
    local function each(close, read)
        at = at + 1
        skip()
        if text:sub(at, at) == close then at = at + 1 return end
        while true do
            read()
            skip()
            local c = text:sub(at, at)
            at = at + 1
            if c == close then return end
            if c ~= "," then fail() end
            skip()
        end
    end

    function value()
        skip()
        local c = text:sub(at, at)
        if c == '"' then return str() end
        if c == "{" then
            local all = {}
            each("}", function()
                if text:sub(at, at) ~= '"' then fail() end
                local key = str()
                skip()
                if text:sub(at, at) ~= ":" then fail() end
                at = at + 1
                all[key] = value()
            end)
            return all
        end
        if c == "[" then
            local all = {}
            each("]", function() all[#all + 1] = value() end)
            return all
        end
        local word = text:match("^[%w%.%+%-]+", at) or fail()
        if words[word] == nil and word ~= "null" and not tonumber(word) then fail() end
        at = at + #word
        if word == "null" then return nil end
        if words[word] ~= nil then return words[word] end
        return tonumber(word)
    end

    local all = value()
    skip()
    if at <= #text then fail() end
    return all
end

return json
