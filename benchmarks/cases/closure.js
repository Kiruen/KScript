function counter(start) {
    let value = start;
    return () => ++value;
}
return function () {
    const next = counter(7);
    let result = 0;
    for (let i = 0; i < 2500; i++) result = next();
    return result;
};
