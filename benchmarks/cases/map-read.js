return function () {
    let total = 0;
    const mapping = new Map([['red',4],['blue',13]]);
    for (let i = 0; i < 12000; i++) total += mapping.get('red') + mapping.get('blue');
    return total;
};
