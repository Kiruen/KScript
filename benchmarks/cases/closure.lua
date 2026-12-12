local function counter(start)
    local value = start
    return function()
        value = value + 1
        return value
    end
end
return function()
    local next_value, result = counter(7), 0
    for i = 1, 2500 do result = next_value() end
    return result
end
