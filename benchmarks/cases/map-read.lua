return function()
    local total, mapping = 0, {red=4, blue=13}
    for i = 1, 12000 do total = total + mapping['red'] + mapping['blue'] end
    return total
end
