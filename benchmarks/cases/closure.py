def counter(start):
    value = start
    def next_value():
        nonlocal value
        value += 1
        return value
    return next_value

def workload():
    next_value = counter(7)
    result = 0
    for _ in range(2500):
        result = next_value()
    return result
