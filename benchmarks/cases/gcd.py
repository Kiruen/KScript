def gcd(a, b):
    while b != 0:
        r = a % b
        a = b
        b = r
    return a

def workload():
    total = 0
    for i in range(1, 1201):
        total += gcd(i * 35 + 7, i * 11 + 3)
    return total
