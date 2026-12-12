function gcd(a, b) {
    while (b !== 0) {
        const r = a % b;
        a = b;
        b = r;
    }
    return a;
}
return function () {
    let total = 0;
    for (let i = 1; i <= 1200; i++) total += gcd(i*35+7,i*11+3);
    return total;
};
