def counter(start) {
    var value=start
    return func(){
        value+=1;
        return value
    }
}
var next=counter(7), result=0
for(var i=0;i<2500;i+=1){result=next()}
result
