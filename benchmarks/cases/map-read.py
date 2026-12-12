def workload():
    total = 0
    mapping = {'red': 4, 'blue': 13}
    for _ in range(12000):
        total += mapping['red'] + mapping['blue']
    return total
