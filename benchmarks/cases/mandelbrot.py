def workload():
    total = 0
    for y in range(28):
        for x in range(35):
            cr, ci = x / 10 - 2.2, y / 10 - 1.4
            zr, zi, k = 0.0, 0.0, 0
            while k < 25 and zr * zr + zi * zi <= 4:
                re = zr * zr - zi * zi + cr
                zi = 2 * zr * zi + ci
                zr = re
                k += 1
            total += k
    return total
