local function gcd(a, b)
    while b ~= 0 do
        local r = a % b
        a = b
        b = r
    end
    return a
end
return function()
    local total = 0
    for i = 1, 1200 do total = total + gcd(i*35+7, i*11+3) end
    return total
end
