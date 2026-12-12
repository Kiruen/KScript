local workload = assert(loadfile(arg[1]))()
local expected, count, target = tonumber(arg[2]), tonumber(arg[3]), tonumber(arg[4]) / 1000

local function batch(seconds)
    local iterations, elapsed = 0, 0
    local start = os.clock()
    repeat
        assert(workload() == expected, "Workload checksum mismatch")
        iterations = iterations + 1
        elapsed = os.clock() - start
    until elapsed >= seconds
    return ('{"ns":%.3f,"iterations":%d}'):format(elapsed * 1e9 / iterations, iterations)
end

batch(target * 4)
local samples = {}
for i = 1, count do samples[i] = batch(target) end
io.write('{"samples":[' .. table.concat(samples, ',') .. ']}\n')
io.flush()
io.read()
