return function () {
    let total = 0;
    for (let y = 0; y < 28; y++) {
        for (let x = 0; x < 35; x++) {
            const cr = x/10-2.2, ci = y/10-1.4;
            let zr = 0, zi = 0, k = 0;
            while (k < 25 && zr*zr+zi*zi <= 4) {
                const re = zr*zr-zi*zi+cr;
                zi = 2*zr*zi+ci;
                zr = re;
                k++;
            }
            total += k;
        }
    }
    return total;
};
