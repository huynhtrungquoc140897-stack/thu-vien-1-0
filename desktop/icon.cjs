// Windows application icon. Draw the blue book mark as a set of ICO bitmaps.
const fs=require('fs'),path=require('path');
function bitmap(n){
 const bytes=Buffer.alloc(40+n*n*4+Math.ceil(n/32)*4*n);
 bytes.writeUInt32LE(40,0);bytes.writeUInt32LE(n,4);bytes.writeUInt32LE(n*2,8);
 bytes.writeUInt16LE(1,12);bytes.writeUInt16LE(32,14);bytes.writeUInt32LE(n*n*4,20);
 for(let y=0;y<n;y++)for(let x=0;x<n;x++){
  let px=0,c=0;
  for(let i=0;i<4;i++)for(let j=0;j<4;j++){
   let v=(y+(j+.5)/4)/n,u=Math.abs((x+(i+.5)/4)/n-.5);
   if(Math.max(0,u-.27)**2+Math.max(0,Math.abs(v-.5)-.27)**2>.2**2)continue;
   c++;
   let edge=.245+.92*(u-.205)**2;
   if((u<=.345&&v>=edge&&v<=edge+.445&&(u<.029||u>.29||v<edge+.057||v>edge+.382))||
      (u<.345&&v>edge+.488&&v<edge+.531))px++;
  }
  if(c){
   const t=px/c,m=40+4*((n-y-1)*n+x);
   bytes[m]=Math.round((234-54*y/n)*(1-t)+255*t);
   bytes[m+1]=Math.round((118-55*y/n)*(1-t)+255*t);
   bytes[m+2]=Math.round(5+250*t);bytes[m+3]=Math.round(c*255/16);
  }
 }
 return bytes;
}
let sizes=[16,24,32,48,64,128,256],head=Buffer.alloc(6+16*sizes.length),off=head.length;
head[2]=1;head[4]=sizes.length;
let b=sizes.map((n,i)=>{
 const data=bitmap(n),j=6+16*i;
 head[j]=head[j+1]=n%256;head.writeUInt16LE(1,j+4);head.writeUInt16LE(32,j+6);
 head.writeUInt32LE(data.length,j+8);head.writeUInt32LE(off,j+12);off+=data.length;
 return data;
});
fs.writeFileSync(path.join(__dirname,'../build/ThuVien.ico'),Buffer.concat([head,...b]));
