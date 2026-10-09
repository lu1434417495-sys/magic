shader_type canvas_item;
render_mode unshaded;
uniform float elapsed=0.0;
uniform float rise : hint_range(0.0,1.0)=0.0;
uniform float contact : hint_range(0.0,1.0)=0.0;
uniform float dissipation : hint_range(0.0,1.0)=0.0;
uniform float seed=0.0;
uniform vec3 tint : source_color=vec3(.38,.50,.50);
float h(vec2 p){p=fract(p*vec2(121.7,318.3));p+=dot(p,p+36.8+seed*.019);return fract(p.x*p.y);}
float n(vec2 p){vec2 i=floor(p),f=fract(p);f=f*f*(3.0-2.0*f);return mix(mix(h(i),h(i+vec2(1,0)),f.x),mix(h(i+vec2(0,1)),h(i+vec2(1)),f.x),f.y);}
float fbm(vec2 p){float value=n(p)*.56;value+=n(p*2.07+vec2(11.7,4.2))*.28;return value+n(p*4.13+vec2(3.4,16.8))*.16;}
float spike(vec2 p,float center,float height,float width,float lean,float phase){
 float y=1.0-p.y;float yn=y/max(height,.01);
 float active=1.0-smoothstep(height-.035,height+.018,y);
 float taper=width*pow(max(0.0,1.0-yn),.70);
 float strata=floor(yn*7.0);
 float fracture=(h(vec2(strata+phase,seed*.013))-.5)*width*.27*(1.0-yn);
 float ridge=center+lean*yn+fracture;
 float edge=abs(p.x-ridge);
 return (1.0-smoothstep(max(.002,taper-.014),taper+.012,edge))*active;
}
void fragment(){
 vec2 p=UV;float y=1.0-p.y;
 float va=h(vec2(seed*.017,1.3)),vb=h(vec2(seed*.029,7.1)),vc=h(vec2(seed*.041,4.7));
 float main=spike(p,mix(.43,.57,va),mix(.68,.94,vb),mix(.17,.24,vc),mix(-.10,.10,va),1.0);
 float left=spike(p,mix(.20,.31,vb),mix(.34,.63,vc),mix(.105,.17,va),mix(-.15,.02,vb),3.0);
 float right=spike(p,mix(.69,.80,vc),mix(.42,.72,va),mix(.11,.18,vb),mix(-.02,.15,vc),5.0);
 float rear=spike(p,mix(.34,.66,vc),mix(.25,.48,vb),mix(.075,.13,va),mix(-.11,.11,vb),8.0)*step(.34,vc);
 float rock=max(max(main,left),max(right,rear));
 float reveal=1.0-smoothstep(rise-.11,rise+.045,y);
 rock*=reveal;
 float grain=fbm(vec2(p.x*6.3+seed*.031,p.y*8.7));
 float strata=fract(y*7.0+grain*.72+seed*.019);
 float facet_a=step(.48,fract(p.x*5.3+y*2.7+seed*.023));
 float facet_b=step(.57,fract(-p.x*7.1+y*4.2+grain));
 float edge_light=smoothstep(.52,.91,grain)*(1.0-smoothstep(.72,.98,y));
 float crack_path=abs(fract(p.x*3.7+y*1.9+grain*.38+seed*.011)-.5);
 float crack=(1.0-smoothstep(.018,.052,crack_path))*rock*smoothstep(.08,.76,y);
 float flash=exp(-contact*8.0)*step(.001,contact);
 vec3 dark=vec3(.075,.115,.12),mid=max(tint,vec3(.31,.43,.44)),light=vec3(.50,.66,.66);
 vec3 color=mix(dark,mid,.38+grain*.44);
 color=mix(color,light,facet_a*.22+edge_light*.20);
 color*=mix(.76,1.06,facet_b*.48+strata*.20);
 color+=vec3(1.15,.56,.075)*crack*(.62+flash*.58)+vec3(.50,.72,.71)*flash*.13*rock;
 float rim=rock*(1.0-smoothstep(.72,.98,grain));
 float a=(rock*.91+rim*.08+crack*.46)*(1.0-smoothstep(.20,1.0,dissipation));
 COLOR=vec4(color,min(a,.98)*COLOR.a);
}
