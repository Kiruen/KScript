return function()
    local total = 0
    for y = 0, 27 do
        for x = 0, 34 do
            local cr, ci = x/10-2.2, y/10-1.4
            local zr, zi, k = 0.0, 0.0, 0
            while k < 25 and zr*zr+zi*zi <= 4 do
                local re = zr*zr-zi*zi+cr
                zi = 2*zr*zi+ci
                zr = re
                k = k + 1
            end
            total = total + k
        end
    end
    return total
end
