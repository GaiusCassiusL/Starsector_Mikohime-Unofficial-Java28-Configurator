// Generate the orbital chart and shrine fox with Node 22+.
// Both PNGs are embedded at build time. No art tools run in the app.
const fs=require('node:fs'), z=require('node:zlib');
const scale=3,w=780*scale,h=144*scale,stride=w*3+1,data=Buffer.alloc(h*stride);
const rad=Math.PI/180, copper=0xff915f, cream=0xffddb0, lilac=0xb0a2e4;
const clamp=n=>Math.max(0,Math.min(1,n));
let seed=727;
const random=()=>((seed=(Math.imul(1664525,seed)+1013904223)>>>0)/4294967296);
function paint(x,y,color,a){
    if(x<0||x>=w||y<0||y>=h||a<=0)return;
    const p=y*stride+x*3+1;
    for(let i=0;i<3;i++){
        const target=(color>>(16-8*i))&255;
        data[p+i]=Math.round(data[p+i]+(target-data[p+i])*Math.min(1,a));
    }
}
function circle(cx,cy,r,c,alpha=1,glow=false){
    cx*=scale;cy*=scale;r*=scale;
    for(let j=Math.floor(cy-r);j<=cy+r+1;j++)for(let i=Math.floor(cx-r);i<=cx+r+1;i++){
        const d=Math.hypot(i-cx,j-cy);
        paint(i,j,c,alpha*(glow?clamp(1-d/r)**2:clamp(r+.5-d)));
    }
}
function line([ax,ay],[bx,by],c,alpha,width=.8){
    ax*=scale;ay*=scale;bx*=scale;by*=scale;
    const dx=bx-ax,dy=by-ay,len=dx*dx+dy*dy||1,r=(width*scale+1)/2;
    for(let j=Math.max(0,Math.floor(Math.min(ay,by)-r));j<=Math.min(h-1,Math.max(ay,by)+r);j++){
        for(let i=Math.floor(Math.min(ax,bx)-r);i<=Math.max(ax,bx)+r;i++){
            const t=clamp(((i-ax)*dx+(j-ay)*dy)/len);
            paint(i,j,c,alpha*clamp(r-Math.hypot(i-ax-t*dx,j-ay-t*dy)));
        }
    }
}
function track(x,y,a,b=a,tilt=0){
    const u=Math.cos(tilt*rad),v=Math.sin(tilt*rad);
    return (angle,offset=0)=>{
        const X=(a+offset)*Math.cos(angle*rad),Y=(b+offset)*Math.sin(angle*rad);
        return [x+u*X-v*Y,y+v*X+u*Y];
    };
}
function arc(at,color,opacity,from=0,to=360,width=.8){
    for(let n=from;n<to;n+=2)line(at(n),at(Math.min(n+2,to)),color,opacity,width);
}
function beacon([x,y],r,color){
    circle(x,y,r*4,color,.36,true);
    circle(x,y,r+1.2,0x201829);
    circle(x,y,r,color);
}
function compass(x,y,r){
    circle(x,y,2*r,copper,.24,true);
    for(let i=-r*scale;i<=r*scale;i++){
        let half=scale*r*.68*(1-Math.sqrt(Math.abs(i)/(scale*r)))**2;
        for(let j=-Math.ceil(half);j<=half;j++)paint(scale*x+j,scale*y+i,cream,clamp(half+.6-Math.abs(j)));
    }
}
const X=550,Y=71;
// Ink background. Leave the left portion clear for titles and paths.
for(let j=0;j<h;j++)for(let i=0;i<w;i++){
    const x=i/scale,y=j/scale;
    paint(i,j,0x13141f,1);
    paint(i,j,0x443261,.58*clamp(1-Math.hypot((x-632)/350,(y-50)/225)));
    paint(i,j,0x9f4937,.43*clamp(1-Math.hypot((x-X)/190,(y-Y+(x-X)*.28)/95))**2);
}
for(let x=328;x<780;x+=24)for(let y=0;y<144;y+=24)circle(x,y,.62,lilac,.24);
for(let i=0;i<137;i++)circle(325+random()*455,random()*144,.35+random()**3*.87,random()>.5?lilac:cream,.25+.65*random());
for(let j=-6;j<=6;j++){
    line([255,Y+85+j*29],[810,Y-76+j*29],copper,.094,.65);
    line([262,Y-78+j*30],[810,Y+72+j*30],lilac,.09,.65);
}
function constellation(points){
    points.forEach(([x,y],i)=>{
        if(i)line(points[i-1],points[i],lilac,.39);
        circle(x,y,1.5,cream,.85);
    });
}
constellation([[332,54],[409,37],[446,55],[468,22],[493,10]]);
constellation([[668,111],[692,81],[725,94],[755,57],[789,66]]);
for(let [x,y,r] of [[409,37,6],[692,81,7],[471,125,4],[642,24,5],[762,115,4]])compass(x,y,r);
// Inclined ellipses and the angular scale on the inner orbit.
const mid=track(X,Y,113,41,-16),outer=track(X,Y,192,72,-16),dial=track(X,Y,60);
arc(outer,lilac,.42);
arc(track(X,Y,197,77,-16),lilac,.21,2,175);
arc(track(X,Y,160,59,-16),copper,.36);
arc(mid,copper,.82,0,360,1);
arc(track(X,Y,76,28,-16),cream,.53);
arc(dial,copper,.43);
arc(dial,cream,.9,199,252,1.35);
arc(dial,copper,.94,18,71,1.5);
for(let t=0;t<360;t+=4)line(dial(t,3),dial(t,t%20?5:9),t%20?lilac:cream,t%20?.33:.77,.8);
arc(track(X,Y,43),lilac,.56);
arc(track(X,Y,26),copper,.69);
for(let t=0;t<360;t+=10)arc(track(X,Y,33),cream,.52,t,t+2,1);
for(const [at,angle,r,color] of [[mid,147,4,copper],[mid,332,5,cream],[outer,50,3.4,copper],[dial,211,3,cream],[dial,54,3,copper]]){
    const [x,y]=at(angle);
    arc(track(x,y,r+3.5),color,.68);
    beacon([x,y],r,color);
}
// A geometric sun with fine rays at the four compass points.
circle(X,Y,50,copper,.45,true);
circle(X,Y,17,copper);
circle(X,Y,15,0x382133);
for(let t=0;t<360;t+=90){
    const ray=track(X,Y,0);
    line(ray(t,18),ray(t,39),copper,.9,1);
}
for(let i=-8;i<=8;i++){
    const y=i*1.53,dx=Math.sqrt(13**2-y*y);
    line([X-dx,Y+y],[X+dx,Y+y],i<0?cream:copper,1,i<0?1.65:1.05);
}
for(let j=0;j<h;j++)for(let i=0;i<447*scale;i++)
    paint(i,j,0x13141f,clamp((447-i/scale)/129)**1.3);
function word(n){const b=Buffer.alloc(4);b.writeUInt32BE(n);return b;}
function chunk(type,payload){
    const body=Buffer.concat([Buffer.from(type),payload]);
    return Buffer.concat([word(payload.length),body,word(z.crc32(body))]);
}
// The buffers already contain a filter byte at the start of each scanline.
// The chart uses RGB and the crest uses RGBA so the sidebar can show through.
function savePng(file,width,height,format,bytes){
    fs.writeFileSync(__dirname+'/'+file,Buffer.concat([Buffer.from('89504e470d0a1a0a','hex'),
        chunk('IHDR',Buffer.concat([word(width),word(height),Buffer.from([8,format,0,0,0])])),
        chunk('IDAT',z.deflateSync(bytes)),chunk('IEND',Buffer.alloc(0))]));
}
savePng('Orbit.png',w,h,2,data);
// The shrine fox. Mirror the left half of the sprite along its nose.
const mask=[
    'r               ',
    'or              ',
    'oor             ',
    'oorr            ',
    'o ddrr          ',
    'ro dddr         ',
    'ro  dddrr    rrr',
    'ror  dddrroooooo',
    ' ror  ddoooorrro',
    ' roo  rooorrrrrw',
    '  roorooorrrddww',
    '  rrooorrrrddwww',
    '  roorrrrrddwwww',
    '  rrrrrrdddwwwwo',
    ' rrr   dddwwwwoo',
    ' rr www  dwwwooo',
    'rrr wwww  wwoorr',
    'rrdd  ooo  oorrd',
    ' dddw  oo  orrdw',
    'ddwwww    orrdww',
    ' wwwwwwwwoorrwww',
    '   pwwwwoorrwwww',
    '    pppwoorwwwww',
    '      pppwwww   ',
    '        ppwww   ',
    '          ppww  ',
    '           ppwww',
    '             ppw',
    '              pp',
    '               p'
];
const colors={r:0xf25438,o:0xff9960,d:0x992f39,w:0xffeaca,p:0xd59981,' ':0x15141f};
let fox=Buffer.alloc(32*129);
mask.forEach((row,y)=>[...row].forEach((symbol,x)=>{
    if(symbol===' '&&x>y-1&&y<7)return;
    if(symbol===' '&&x<row.search(/\S/))return;
    if(symbol===' '&&y<7&&x>row.trimEnd().length-1)return;
    for(let u of [x,31-x]){
        const p=(y+1)*129+4*u+1;
        fox.writeUIntBE(colors[symbol],p,3);fox[p+3]=255;
    }
}));
savePng('Fox.png',32,32,6,fox);
