var total=0
for(var y=0;y<28;y+=1){
    for(var x=0;x<35;x+=1){
        var cr=x/10-2.2,ci=y/10-1.4,zr=0,zi=0,k=0;
        while k<25 && zr*zr+zi*zi<=4 {
            var re=zr*zr-zi*zi+cr;
            zi=2*zr*zi+ci;
            zr=re;
            k+=1
        }
        total+=k
    }
}
total
