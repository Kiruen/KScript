def gcd(a,b){
    while b!=0 {
        var r=a%b;
        a=b;
        b=r
    }
    return a
}
var total=0
for(var i=1;i<=1200;i+=1){total+=gcd(i*35+7,i*11+3)}
total
