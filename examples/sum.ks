def sumEven(values) {
    var total = 0
    foreach (x in values) {
        if x % 2 != 0 { continue }
        total += x
    }
    return total
}

var numbers = [1, 2, 3, 4, 5, 6]
print(len(numbers), sumEven(numbers))
