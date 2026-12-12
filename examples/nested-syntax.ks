def makeClassifier(threshold,) {
    def classify(n) {
        match n
        when 0 { return 'zero' }
        default { return n < threshold ? 'small' : 'large' }
    }
    return classify
}

var result = {
    'label': makeClassifier(10)(7),
    'count': len([[], [1, 2,],]),
}
print(result['label'], result['count'])
