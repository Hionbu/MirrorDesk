// Procedurally drawn, local test patterns. No photographs or device captures.
(function (root) {
  'use strict';
  const paths = {
    flask:'M9 3h6m-5 0v7L4 19q-1 2 2 2h12q3 0 2-2l-6-9V3M8 14h8',
    phone:'M8 2h8q3 0 3 3v14q0 3-3 3H8q-3 0-3-3V5q0-3 3-3ZM11 18h2',
    help:'M22 12a10 10 0 1 1-20 0 10 10 0 1 1 20 0M9 9a3 3 0 1 1 5 2.3Q12 12.5 12 14m0 3h.01',
    info:'M22 12a10 10 0 1 1-20 0 10 10 0 1 1 20 0M12 11v5m0-9h.01',
    grid:'M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h7v7h-7z',
    single:'M5 3h14q2 0 2 2v14q0 2-2 2H5q-2 0-2-2V5q0-2 2-2z',
    plus:'M12 4v16M4 12h16', pointer:'M3 3l17 7-7 3-3 7z',
    stop:'M5 5h14v14H5z', expand:'M9 4H4v5m11-5h5v5M4 15v5h5m11-5v5h-5',
    shrink:'M4 9h5V4m11 5h-5V4M9 20v-5H4m11 5v-5h5',
    pin:'M14 3l7 7m-8-6-4 6-5 1 9 9 1-5 6-6M3 21l5-5',
    broken:'M6 2v4m-4 4h4m12 4h4m-4 4v4M9 15l6-6M11 6l2-2a5 5 0 0 1 7 7l-2 2M6 11l-2 2a5 5 0 0 0 7 7l2-2',
    power:'M12 2v9M6 5a9 9 0 1 0 12 0',
    refresh:'M3 11a9 9 0 1 1 2 7M3 5v6h6',
    close:'M6 6l12 12M6 18 18 6',
    flash:'M8 3h8l-1 5H9zM10 11h4v10h-4z',
    camera:'M3 7h4l2-3h6l2 3h4v12H3zM16 13a4 4 0 1 1-8 0 4 4 0 1 1 8 0'
  };
  function icon(name) {
    return '<svg aria-hidden="true" class="ico" viewBox="0 0 24 24"><path d="'+paths[name]+'"/></svg>';
  }

  function landscape(i, uid) {
    let seed = 179 + i;
    const rand = () => (seed = seed * 16807 % 2147483647) / 2147483647;
    const colors = [
      ['#121442','#4145a9','#9e9bff','#ffd7cd','#8886e1','#565bc3','#35419d','#1c286e','#0e1741'],
      ['#722e56','#d26460','#ffac68','#ffe6a2','#f69459','#dc5941','#a8313c','#691d38','#320f2b'],
      ['#051a39','#064462','#24bda8','#adf6cc','#3faca4','#167986','#095162','#063343','#021929']
    ][i];
    const sun = [280,150,100][i], sy = [292,383,320][i];
    const grad = (name, stops) => '<linearGradient id="'+uid+name+'" x2="0" y2="1">'+
      stops.map((c,j)=>'<stop offset="'+j/(stops.length-1)+'" stop-color="'+c+'"/>').join('')+'</linearGradient>';
    const ref = n => 'url(#'+uid+n+')';
    let svg = '<svg class="wall" viewBox="0 0 400 860" preserveAspectRatio="xMidYMid slice" aria-hidden="true"><defs>'+
      grad('sky',colors.slice(0,4))+grad('water',[colors[3],colors[5],colors[7],colors[8]])+
      '<radialGradient id="'+uid+'halo"><stop stop-color="#fffad5" stop-opacity=".75"/><stop offset="1" stop-color="#fffad5" stop-opacity="0"/></radialGradient></defs>'+
      '<path fill="'+ref('sky')+'" d="M0 0h400v540H0z"/>';
    if (i!==1) for (let j=0;j<128;j++)
      svg+='<circle fill="white" opacity="'+rand().toFixed(2)+'" cx="'+Math.floor(rand()*400)+'" cy="'+Math.floor(rand()*365)+'" r="'+(rand()+0.35).toFixed(2)+'"/>';
    if (i===2) for(let j=0;j<80;j++)
      svg+='<path fill="none" stroke="#87ffc1" stroke-width="3" opacity=".024" d="M-10 '+(360-j*1.6)+'C170 '+(220-j*1.8)+' 250 '+(440-j)+' 430 '+(76-j*1.6)+'"/>';
    svg+='<circle cx="'+sun+'" cy="'+sy+'" r="'+[68,172,70][i]+'" fill="'+ref('halo')+'"/>'+
      '<circle cx="'+sun+'" cy="'+sy+'" r="'+[18,45,15][i]+'" fill="#fffad9"/>';
    if(i===1) for(let j=0;j<6;j++)
      svg+='<path stroke="#773239" stroke-width="2" fill="none" d="M'+Math.round(231+rand()*108)+' '+Math.round(295+rand()*50)+'q7-2 12 5q3-7 11-7"/>';
    function ridge(y, color, trees=false) {
      let d = 'M-2 870', noise = 0, forest='';
      for (let x=0;x<=400;x+=2) {
        const n=Math.min(3,Math.floor(x/100)), f=x/100-n;
        noise = noise*.92 + (rand()-.5)*(i===1?3:8);
        const h=Math.floor(y[n]*(1-f)+y[n+1]*f+noise);
        d+='L'+x+' '+h;
        if(trees && rand()<.36) {
          const t=Math.floor(rand()*47+9);
          forest+='M'+x+' '+(h-t)+'l-'+Math.floor(t*.15)+' '+(t+9)+'h'+Math.floor(t*.30)+'z';
        }
      }
      svg+='<path fill="'+colors[color]+'" d="'+d+'V870Z'+forest+'"/>';
    }
    ridge([365,422,393,437,369],4);
    ridge(i===0?[398,320,427,465,410]:[396,467,450,373,339],5);
    ridge([430,460,495,434,412],6);
    ridge([449,499,516,490,423],7,i===2);
    svg+='<path fill="'+ref('water')+'" d="M0 518h400v342H0z"/>';
    for(let j=0;j<182;j++){
      const t=rand(), w=rand()*62+2;
      svg+='<rect x="'+Math.round(sun+(rand()-.5)*(110+210*t)-w/2)+'" y="'+Math.round(518+224*t)+'" width="'+Math.round(w)+'" height="'+(j%3+1)+'" rx="1" opacity="'+(.68*rand()*(1-t)).toFixed(2)+'" fill="#fffad3"/>';
    }
    ridge(i===1?[566,660,730,679,563]:[532,602,693,722,747],7,i===2);
    ridge([723,765,703,675,590],8,i===2);
    return svg+'</svg>';
  }
  function phone(i, uid) {
    return '<div class="phone"><div class="display">'+landscape(i,uid)+
      '<div class="island"></div><svg class="status" viewBox="0 0 60 12" fill="white"><path d="M0 11V8h3v3zM5 11V6h3v5zM10 11V4h3v7zM15 11V1h3v10zM22 4q7-6 14 0l-7 8z"/><rect x="40" y="1" width="17" height="10" rx="3" fill="none" stroke="white"/><rect x="42" y="3" width="13" height="6" rx="1"/><path d="M59 4v4" stroke="white"/></svg>'+
      '<div class="date"></div><div class="time"></div><div class="shortcuts"><span>'+icon('flash')+'</span><span>'+icon('camera')+'</span></div><div class="home"></div><div class="cursor"></div></div></div>';
  }
  root.Art = {icon, phone};
})(globalThis);
