return function()
    local total = 0
    for i = 1, 20000 do total = total + i end
    return total
end
