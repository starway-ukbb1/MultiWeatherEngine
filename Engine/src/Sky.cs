using System;
using UnityEngine;
using static MultiWeatherEngine.SkyBatch;
using static MultiWeatherEngine.Forecast;

namespace MultiWeatherEngine
{
    internal sealed class Sky : IDisposable
    {
        struct Particle { internal float x,y,size,phase; }
        readonly SkyBatch back,front;
        readonly VolumeClouds volumes;
        readonly Particle[] particles=new Particle[900];
        readonly System.Random random=new System.Random(3371);
        readonly Vector2[] bolt=new Vector2[33];
        
        readonly double[] shift=new double[4];
        SurfaceGrid source;
        double epoch;
        float drift,scroll,phase,age=10,wait=2,lightX,aspect,ground,pixel,fade;
        public int Quads => back.Count+front.Count+volumes.Slices;
        public Sky(Texture2D atlas)
        {
            Shader shader=Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
            if(!shader) throw new InvalidOperationException("SFS sprite shader not available");
            volumes=new VolumeClouds(shader);
            back=new SkyBatch(atlas,shader,3600,3000);
            front=new SkyBatch(atlas,shader,2370,3990);
            for(int i=0;i<particles.Length;i++)
                particles[i]=new Particle{x=Next(),y=Next(),size=Next(),phase=Next()*6.283f};
        }
        float Next()=>(float)random.NextDouble();
        static float Wrap(float f)=>f-Mathf.Floor(f);
        static Color Tint(Color rgb,float alpha) {rgb.a=Clamp(alpha);return rgb;}
        static Color RGB(int hex,float a=1)=>new Color(((hex>>16)&255)/255f,((hex>>8)&255)/255f,(hex&255)/255f,a);
        static readonly Color light=RGB(0xfff9ed), dark=RGB(0x384b65), white=Color.white;
        public void Reset() {age=10;wait=1.8f;front.Hide();}
        public void Dispose() {back.Dispose();front.Dispose();volumes.Dispose();}

        internal bool Render(SFS.WorldBase.Planet planet,float terrainHeight,Snapshot field,Camera camera, Weather w, Climate zone, float height, float air, float agl,
            float tilt, float vx, float vy, float dt, int budget, bool lightning,
            double longitude,double radius,double seconds,float deck,float zoomRatio)
        {
            back.Begin();front.Begin();
            float span=camera.orthographic ? camera.orthographicSize*2 :
                2*Mathf.Abs(camera.transform.position.z)*Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f);
            span=Mathf.Max(span,.5f);
            float airFade=1-Ramp(.28f,.66f,height/air);
            fade=airFade*(1-Ramp(2.65f,8.8f,zoomRatio));
            float section=zone==Climate.Temperate&&field.Mode==Mode.Auto?
                airFade*Section(zoomRatio)*WallFade(zoomRatio):0;
            if (fade<.004f&&section<.004f) {front.Hide();return false;}
            pixel=1f/Mathf.Max(360,camera.pixelHeight);
            aspect=Mathf.Clamp(camera.aspect, .5f, 5);
            volumes.Begin(aspect,budget,seconds);
            // Beyond the ordinary decks only draw the storm cross-section.
            if(fade<.004f){
                front.Hide();
                phase=Mathf.Repeat(phase+dt,Mathf.PI*200);
                Cyclones(field,longitude,radius,terrainHeight,agl,span,section);
                var rot=Quaternion.Euler(0,0,tilt);
                back.Draw(camera,24,rot);volumes.Draw(camera,rot);
                return false;
            }
            ground=Mathf.Clamp(-agl/span,-2,.54f);
            float z=Mathf.Max(0,agl/air);
            drift=Mathf.Repeat(drift+dt*w.Wind*.00125f,120);
            scroll=Mathf.Repeat(scroll+dt*Mathf.Clamp(vx,-240,240)/(1400+span*2),120);
            phase=Mathf.Repeat(phase+dt,Mathf.PI*200);
            bool thunder=Flash(w,zone!=Climate.Hot&&zone!=Climate.Arid&&lightning && zoomRatio<.93f,dt);
            float flash=age<.65f ? (Mathf.Exp(-age*8)+.47f*Mathf.Exp(-Mathf.Abs(age-.21f)*28))*w.Storm:0;
            Atmosphere(field,w,zone,agl,flash,budget,longitude,radius,seconds,deck,span,zoomRatio);
            float mist=Mathf.Max(Mathf.Max(w.Fog,w.Dust),Mathf.Max(w.Snow*.45f,1-Mathf.Exp(-12*w.SprayBeta)));
            if(mist>.035f&&agl<span*.65f+220){
                var tint=w.Dust>.2f?RGB(0xe5ac72):RGB(0xe5f1fd);
                for(int i=0;i<9;i++){
                    float k=Cell(34,i,3);
                    float x=(Wrap(i/9f+drift*.12f)-.5f)*(aspect+1.3f);
                    float h=(49+176*k)/span;
                    volumes.Puff(VolumeClouds.Drift,x,-agl/span+h*.38f,.62f+160/span,h,
                        h*Mathf.Clamp(w.Wind*.015f,-.42f,.42f),mist*fade*.49f,tint,tint,k);
                }
            }
            if(zone==Climate.Temperate||zone==Climate.Arid)
                VortexDetail(planet,field,longitude,terrainHeight+agl,span);
            if(zone==Climate.Temperate)Structure(planet,terrainHeight,field,longitude,w,span,deck,agl,zoomRatio,budget);
            if(age<.42f && w.Storm>.15f) Lightning(w);
            // Blend into the orbital layer over the whole transition interval.
            if(zone==Climate.Temperate && zoomRatio>.24f && zoomRatio<8.6f)
            {
                RainBands(field,longitude,radius,agl,span,zoomRatio,budget);
            }
            if(section>.004f)Cyclones(field,longitude,radius,terrainHeight,agl,span,section);

            fade*=1-Ramp(.54f,1.5f,zoomRatio);
            Haze(w,span,flash,budget);
            float near=fade*(1-Ramp(550,2200,span));
            if (near>.005f)
                Precipitation(w,Mathf.Clamp(vx/(span+38),-1.6f,1.6f),Mathf.Clamp(vy/(span+38),-1.5f,2.8f),dt,budget,near);
            var rotation=Quaternion.Euler(0,0,tilt);
            back.Draw(camera,24,rotation);
            volumes.Draw(camera,rotation);
            front.Draw(camera,Mathf.Min(-.6f,camera.transform.position.z*.86f),rotation);
            return thunder;
        }

        // Cache only distant background cells. Wind, immersion, wall profiles
        // and the centre column are always evaluated from the live snapshot.
        struct DistantCell {
            internal double Angle,Time,Start;
            internal int Key;
            internal Weather Value;
            internal bool Valid;
        }
        readonly DistantCell[] distant=new DistantCell[512];
        Weather Background(Snapshot field,double angle,int tile,int layer,float zoom){
            if(zoom<1||field.Zone!=Climate.Temperate)return field.Column(angle);
            ref DistantCell cell=ref distant[layer*128+(tile&127)];
            double age=field.Time-cell.Time;
            if(cell.Valid&&cell.Key==field.Key&&cell.Start==field.Choice.Start&&age>=0&&
                age<.065+.008*(tile&7)&&Math.Abs(angle-cell.Angle)*field.Grid.Radius<16)
                return cell.Value;
            cell.Angle=angle;cell.Time=field.Time;cell.Start=field.Choice.Start;
            cell.Key=field.Key;cell.Value=field.Column(angle);cell.Valid=true;
            return cell.Value;
        }
        void Atmosphere(Snapshot field,Weather w,Climate zone,float height,float flash,int budget,
            double longitude,double radius,double seconds,float deck,float span,float zoom)
        {
            var centre=zone==Climate.Temperate?field.Column(longitude):w;
            var localShape=CloudProfile.From(centre);
            float shade=w.Shade,cloud=localShape.Amount;
            float storm=localShape.Tower;
            float local=fade*(1-Ramp(.38f,3.95f,zoom));
            // Retain the game's own horizon and zenith colours. Tint only the weather layer.
            Color low=Color.Lerp(RGB(0xd3e5f2),RGB(0x4b5d75),shade);
            Color high=Color.Lerp(RGB(0x80afdf),RGB(0x182941),shade);
            if(zone==Climate.Arid || zone==Climate.Hot)low=Color.Lerp(RGB(0xf6c18a),low,shade);
            if(zone==Climate.Titan)low=RGB(0xd7904a);
            if(zone.Giant()){
                low=Color.Lerp(CloudBelts.Light(zone),CloudBelts.Dark(zone),shade);
                high=Color.Lerp(low,RGB(0x202336),.6f);
            }
            back.Quad(Solid,0,.41f,6,1.94f,Tint(low,local*shade*.28f),
                Tint(high,local*shade*1.7f));
            float circumference=(float)(2*Math.PI*radius);
            double east=.25-longitude/(2*Math.PI);
            float haze=Ramp(.05f,.85f,zoom);
            Color top=Color.Lerp(white,RGB(0x738397),shade*shade);
            Color bottom=Color.Lerp(RGB(0xd3e5f6),RGB(0x344862),shade);
            if(zone!=Climate.Temperate){bottom=Color.Lerp(bottom,low,.76f);top=Color.Lerp(top,low,.38f);}
            bottom=Color.Lerp(bottom,white,haze*.63f);
            top=Color.Lerp(top,white,flash*.75f);
            bottom=Color.Lerp(bottom,RGB(0xcadfff),flash*.57f);
            if(source!=field.Grid){source=field.Grid;Array.Clear(shift,0,4);epoch=seconds;Array.Clear(distant,0,distant.Length);}
            double elapsed=seconds-epoch;epoch=seconds;
            for(int layer=0;layer<4;layer++)
            {
                // The cloud planes and widths are in metres. Only their projection changes on zoom.
                float layerHeight=deck*(layer==0?3.35f:layer==1?1.76f:layer==2?1:.61f);
                float depth=deck*(layer==0?7.6f:layer==1?5:layer==2?2.03f:1.55f);
                float projection=span+depth;
                float spacing=deck*(layer==0?5:layer==1?3.2f:layer==2?1.86f:1.2f);
                int count=Mathf.Max(12,Mathf.RoundToInt(circumference/spacing));
                spacing=circumference/count;
                float stride=spacing/projection;
                float altitude=Mathf.Lerp(centre.CloudBase,centre.CloudTop,layer==0?1:layer==1?.53f:layer==2?.18f:0);
                shift[layer]=(shift[layer]+elapsed*field.AtLayer(longitude,altitude).Wind)%circumference;
                double cell=(east-shift[layer]/circumference)*count+layer*.365;
                int first=(int)Math.Floor(cell%count);
                float fraction=(float)(cell-Math.Floor(cell));
                int reach=Mathf.Min(46,Mathf.CeilToInt(aspect*.58f/stride)+2);
                for(int j=-reach;j<=reach;j++)
                {
                    int i=((first+j)%count+count)%count;
                    float x=(j-fraction)*stride;
                    float k=Cell(304+layer,i,8),q=Cell(810+layer,i,23);
                    if(Math.Abs(x)>aspect*.56f+stride*1.3f)continue;
                    var col=Background(field,longitude-x*projection/radius,i,layer,zoom);
                    var shape=CloudProfile.From(col);
                    float weight=Ramp(0,.85f*stride,Mathf.Abs(x));
                    float sheet=Mathf.Lerp(localShape.Layer,shape.Layer,weight);
                    float line=Mathf.Lerp(localShape.Line,shape.Line,weight);
                    float lens=Mathf.Lerp(localShape.Lens,shape.Lens,weight);
                    float water=Mathf.Lerp(cloud,col.Cover,weight);
                    float lift=Mathf.Lerp(storm,shape.Tower,weight);
                    float width=stride*(.89f+.71f*k+.68f*water)*(1+.51f*sheet+.31f*lens-.18f*line);
                    float baseM=Mathf.Lerp(centre.CloudBase,col.CloudBase,weight);
                    float topM=Mathf.Lerp(centre.CloudTop,col.CloudTop,weight);
                    layerHeight=layer==0?topM:layer==1?Mathf.Lerp(baseM,topM,.53f):
                        layer==2?baseM+(topM-baseM)*.18f:baseM;
                    if(Math.Abs(x)>aspect*.51f+width*.53f)continue;
                    float flat=Mathf.Max(sheet,lens);
                    float cy=(layerHeight*(1+(.32f*q-.17f)*(1-.9f*flat))-height)/projection;
                    float h=width*(layer==0?.135f:.106f+.088f*q+.123f*lift);
                    h=Mathf.Min(h*(1-.64f*flat),1.56f*layerHeight/projection);
                    if(Math.Abs(cy)>.58f+h*.5f)continue;
                    float replace=zone==Climate.Temperate&&field.Mode==Mode.Auto?
                        Section(zoom)*Organized(col.Pattern)*Clamp(col.Pattern.Wall*2+col.Pattern.Eye+.7f*col.Pattern.Bands):0;
                    float alpha=(1-.92f*replace)*fade*(1-.43f*haze)*Ramp(k*.79f-.11f,k*.79f+.21f,water);
                    if(layer==0)
                    {
                        float veil=(1-replace)*fade*water*(1-shade*.7f);
                        volumes.Puff(VolumeClouds.Sheet,x,cy,width,h*1.22f,width*.09f,veil*.15f,top,white,q);
                        back.Stamp(Veil,x,cy,width,h,Tint(white,veil*.17f));
                        continue;
                    }
                    alpha*=layer==1?.25f:layer==2?.43f:.29f;
                    alpha*=Ramp(.048f,.38f,water)*(.6f+.56f*q+lift*.74f);
                    if(alpha<.008f)continue;
                    // Select the density field by the local column. Replace
                    // the opaque core of the old sprite, keeping its soft fringe.
                    int fieldType=lens>.4f?VolumeClouds.Lens:sheet>.45f?VolumeClouds.Sheet:
                        lift>.47f&&layer==1?VolumeClouds.Turret:VolumeClouds.Cumulus;
                    volumes.Puff(fieldType,x,cy,width*1.05f,h*1.37f,
                        width*Mathf.Clamp(col.Wind*.0014f,-.19f,.19f),alpha*1.34f,
                        Color.Lerp(bottom,RGB(0xbad0df),.41f),Color.Lerp(top,white,.58f),q);
                    alpha*=.58f;
                    if(flat>.01f){
                        back.Quad(Veil,x,cy,width*1.42f,h*1.5f,Tint(bottom,alpha*flat),Tint(top,alpha*flat));
                        back.Quad(Mist,x,cy,width,h*1.26f,Tint(bottom,alpha*flat),Tint(top,alpha*flat));
                        alpha*=1-.73f*flat;
                    }
                    // Blend a soft brush with a shallow cumulus core, graduating into SFS' translucent streaks.
                    back.Quad(Mist,x,cy,width,h*1.23f,Tint(bottom,alpha*.72f),Tint(top,alpha*.84f));
                    if(budget==0 && layer==1)continue;
                    int tile=(int)(Cell(91+layer,i,6)*6);
                    float visible=alpha*(.94f+.71f*lift)*(1-.24f*haze);
                    if(budget>0){
                        Color umbra=Color.Lerp(RGB(0x728eac),RGB(0x1d2c43),shade);
                        back.Quad(tile,x+.035f*width,cy-.07f*h,width*1.02f,h*1.03f,Tint(umbra,visible*.46f),Tint(bottom,visible*.51f));
                    }
                    back.Quad(tile,x,cy+h*.08f,(i%2==0?width:-width),h,Tint(bottom,visible),Tint(top,visible));
                    if(budget>0 && layer<3 && lift>.17f){
                        // Rounded sunlit turrets, a self-shadowed underside and a sheared anvil.
                        int lobes=budget==2?6:3;
                        for(int b=0;b<lobes;b++){
                            float f=(b+.5f)/lobes-.5f;
                            float r=Cell(338+i,b,layer),r2=Cell(510+i,b,layer);
                            float size=h*(.57f+.66f*r+lift*.43f);
                            float by=cy+size*(.24f-.69f*f*f);
                            float bx=x+f*width*.69f+.11f*size*col.Pattern.Shear;
                            float value=visible*lift*(.53f+.39f*r2);
                            Color rim=Color.Lerp(top,light,.19f+.37f*r);
                            back.Quad((tile+b)%6,bx,by,size*1.65f,size,Tint(bottom,value),Tint(rim,value));
                            back.Stamp(Mist,bx-size*.13f,by+size*.17f,size*.87f,size*.59f,Tint(rim,value*.47f));
                        }
                        if(layer==1){
                            float anvil=Mathf.Lerp(localShape.Anvil,shape.Anvil,weight);
                            float driftSide=Mathf.Clamp(col.Wind*.09f,-1,1);
                            back.Stamp(Veil,x+width*driftSide*.32f,cy+h*.72f,width*(1.05f+.72f*anvil),h*.54f,Tint(top,visible*anvil));
                            float baseY=(baseM-height)/projection;
                            back.Quad(Mist,x,Mathf.Lerp(cy,baseY,.57f),width*.95f,Math.Abs(cy-baseY)*1.9f,Tint(bottom,visible*lift),Tint(top,visible*lift*.78f));
                        }
                    }
                    if(budget>0)back.Stamp(Veil,x-.12f*width,cy,width*1.3f,h*.71f,Tint(top,alpha*.47f));
                }
            }
        }
        void VortexDetail(SFS.WorldBase.Planet planet,Snapshot f,double a,float altitude,float span){
            var world=f.Choice.World;
            if(world==null||f.Mode!=Mode.Auto)return;
            float dt=(float)(f.Time-world.Time);
            foreach(var b in world.Items){
                bool dust=b.Local==Meso.DustDevil;
                if(!dust&&b.Pair==null)continue;
                float d=world.Offset(b,f.Time,a);
                if(Math.Abs(d)>aspect*.57f*span+b.Radius)continue;
                double center=a+d/world.Radius;
                var site=f.Grid.At(center,out float h);
                if(dust){
                    if(span>12500)continue;
                    if(planet.data.hasTerrain)h=(float)planet.GetTerrainHeightAtAngle(center,true);
                    if(planet.data.hasWater&&h<=0)continue;
                }
                float x=-d/span,y=(h-altitude-(float)(world.Radius*(1-Math.Cos(d/world.Radius))))/span;
                float power=fade*Clamp(b.Weight(dt));
                if(!b.Big)power*=Dynamics.Support(world,b,f.Time,center);
                if(power<.015f)continue;
                var w=f.Column(center);
                float size=b.Radius/span;
                if(dust){
                    power*=Dynamics.DevilHeat(b,f.Zone,f.Seed,f.Time,f.Period,world.Radius)*(1-Ramp(4700,12500,span));
                    if(power<.01f||site.Sea)continue;
                    float r=(7+4*b.Grade)/span,high=Dynamics.DevilHeight(b)/span;
                    float lean=high*Mathf.Clamp(w.Wind*.009f,-.3f,.3f);
                    float clock=(float)(f.Time%(Math.PI*200))+b.Id;
                    Color earth=RGB(0xa46132),sand=RGB(0xffda9f);
                    for(int j=0;j<26;j++){
                        float t=j/25f,angle=clock*2.6f-12*t;
                        float noise=Cell(b.Id,38,j);
                        float curl=Mathf.Sin(angle*2+5*noise);
                        float dx=lean*t*t+r*(.24f+.43f*t)*Mathf.Sin(angle);
                        float density=power*(1-Ramp(.19f,.97f,t))*(.18f+.18f*noise);
                        float spread=r*(1.65f+.71f*noise+1.6f*t+2.6f*(1-Ramp(0,.16f,t)));
                        volumes.Puff(VolumeClouds.Cumulus,x+dx+curl*r*.22f,y+t*high,spread,high*.22f,
                            lean*.17f,density,earth,sand,t);
                        volumes.Puff(VolumeClouds.Drift,x+dx+curl*r*(.7f+1.6f*t),y+t*high,
                            spread*1.64f,high*.27f,lean*.25f,density*.46f,earth,sand,noise);
                    }
                    volumes.Puff(VolumeClouds.Roll,x,y+r*.44f,r*5,r*1.6f,0,power,earth,sand,.4f);
                }
                if(b.Pair==null)continue;
                b.Project(dt,out float z);
                float t0=b.Pair.Progress(dt);
                float alpha=power*Mathf.Sin(t0*Mathf.PI)*(dust?1:w.Cover);
                if(alpha<.01f)continue;
                float level=dust?Dynamics.DevilHeight(b)*.33f:w.CloudBase;
                float extent=Math.Min(size*.24f,(dust?90:Math.Max(180,w.CloudTop-w.CloudBase))/span);
                for(int j=0;j<12;j++){
                    float v=j/12f,ang=6.283f*(v+t0*b.Pair.hand*1.4f);
                    float swirl=extent*(.35f+.6f*v);
                    volumes.Puff(dust?VolumeClouds.Drift:VolumeClouds.Cumulus,x+swirl*Mathf.Cos(ang),
                        y+level/span+swirl*(.65f+.42f*Mathf.Sin(ang))+.14f*extent*Mathf.Clamp(z/Math.Max(1,b.Radius)*5,-1,1),
                        extent*.72f,extent*.45f,0,alpha*.48f,dust?RGB(0xa46132):RGB(0x516379),
                        dust?RGB(0xffda9f):white,v);
                }
            }
        }
        void Structure(SFS.WorldBase.Planet planet,float terrainHeight,Snapshot field,double longitude,Weather w,float span,float deck,float height,float zoom,int budget)
        {
            float strength=fade*(1-Ramp(2.6f,7.8f,zoom));
            float x=-w.Pattern.cellOffset*.6f;
            if(w.Rain>.15f || w.Snow>.14f || w.Dust>.2f)
            {
                Color tone=w.Dust>.2f?RGB(0xbb7942):w.Snow>.2f?RGB(0xc3d8ea):RGB(0x394d65);
                float a=strength*Mathf.Max(w.Dust,Mathf.Max(w.Snow,w.Rain));
                float ceiling=(w.CloudBase-height)/(span+deck*1.9f);
                for(int i=0;i<7;i++)
                {
                    float sx=x+(i-3)*.24f+.12f*Mathf.Sin(i*2+phase*.13f);
                    back.Stamp(Mist,sx,(ceiling+ground)*.5f,.53f,Mathf.Abs(ceiling-ground)*1.7f,Tint(tone,a*.28f));
                }
            }
            var world=field.Choice.World;
            if(world==null||field.Mode!=Mode.Auto)return;
            float dt=(float)(field.Time-world.Time);
            foreach(var b in world.Items){
                if(b.Big||!Scale.Convective(b.Local)||b.Local==Meso.Haboob)continue;
                float d=world.Offset(b,field.Time,longitude),cx=-d/span;
                if(Math.Abs(d)>aspect*span*.6f+3400)continue;
                double center=longitude+d/world.Radius;
                float power=b.Weight(dt)*Dynamics.Support(world,b,field.Time,center);
                if(power<.015f)continue;
                if(b.Local==Meso.Tornado){
                    var site=field.Grid.At(center,out _);
                    float h=planet.data.hasTerrain?(float)planet.GetTerrainHeightAtAngle(center,true):0;
                    site.Sea=planet.data.hasWater&&h<=0;
                    if(site.Sea)h=0;
                    Weather column=field.Read(center,h+10,10,site);
                    Pattern vortex=Dynamics.Local(b,b.Local,field.Seed,0,power,1,0,site,field.Time/field.Period);
                    vortex.CoreDistance=d;
                    vortex.Foot=h-terrainHeight-(float)(world.Radius*(1-Math.Cos(d/world.Radius)));
                    column.Pattern=vortex;column.Funnel=Clamp(vortex.Vortex);
                    Funnel(column,span,height,strength,budget,b.Id);
                    continue;
                }
                var host=field.Column(center);
                var shape=CloudProfile.From(host);
                // Never paint a synthetic tower over an inactive, dry or
                // snow-dominated cell. Rainbands use the circulation itself.
                if(b.Local==Meso.Spiral || shape.Tower<.03f || host.Snow>.15f)continue;

                float impactX=cx;
                if(b.Local==Meso.Burst)cx+=Population.BurstOffset(b)/span;
                float companion=strength*power*shape.Amount*shape.Tower*Ramp(1100,3800,span);
                if(companion<.01f&&b.Local!=Meso.Burst)continue;
                float width=Mathf.Clamp(b.Radius*(.19f+.13f*shape.Line),1400,7400)/span;
                field.Grid.At(center,out float floor);
                float foot=(floor-terrainHeight-height-(float)(world.Radius*(1-Math.Cos(d/world.Radius))))/span;
                float bottom=foot+host.CloudBase/span;
                float tower=(host.CloudTop-host.CloudBase)/span;
                if(companion>=.01f&&Mathf.Abs(cx)<aspect*.5f+width){
                    volumes.Puff(VolumeClouds.Turret,cx,bottom+tower*.45f,width*1.57f,tower*1.24f,
                        width*Mathf.Clamp(host.Wind*.008f,-.34f,.34f),companion*.91f,
                        RGB(0x475971),RGB(0xe7f1fa),Cell(68,b.Id,7));
                    back.Stamp(Mist,cx,(bottom+foot)*.5f,width*.66f,1.8f*host.CloudBase/span,Tint(RGB(0x334359),companion*.65f*host.Rain));
                    for(int j=-2;j<=2;j++){
                        float rise=tower*(1-.14f*Mathf.Abs(j)+.05f*Mathf.Sin(j*4+phase*.14f));
                        back.Quad(Mist,cx+j*.16f*width,bottom+.44f*rise,.67f*width,rise*1.76f,
                            Tint(RGB(0x27384f),companion*.85f),Tint(RGB(0xd2e2ed),companion*.77f));
                    }
                    back.Stamp(Mist,cx,bottom,width,Mathf.Min(.3f*tower,host.CloudBase/span),Tint(RGB(0x21334d),companion*.9f));
                }
                if(b.Local==Meso.Burst && host.Vertical<-.05f){
                    float h=planet.data.hasTerrain?(float)planet.GetTerrainHeightAtAngle(center,true):0;
                    if(planet.data.hasWater)h=Math.Max(0,h);
                    float impact=(h-terrainHeight-height-(float)(world.Radius*(1-Math.Cos(d/world.Radius))))/span;
                    Downburst(host,impactX,impact,span,b.Radius,strength*power,b.Id,field.Time);
                }
            }
        }
        void Downburst(Weather w,float axis,float foot,float span,float cellSize,float strength,int id,double seconds){
            float root=foot+w.CloudBase/span;
            float speed=Clamp(-w.Vertical/26);
            float power=Clamp(strength*1.3f)*speed*(.46f+.54f*w.Rain);
            float radius=Dynamics.BurstRadius(cellSize)/span;
            if(power<.02f||Math.Abs(axis)>aspect*.6f+radius*3.6f)return;
            float clock=(float)(seconds%628.31853)+Cell(id,9,3)*6.28f;
            float drop=root-foot;
            float lean=radius*Mathf.Clamp(w.Wind*.008f,-.27f,.27f);
            volumes.Puff(VolumeClouds.Cumulus,axis-lean,root+drop*.16f,radius*4.3f,drop*1.25f,
                -lean,power,RGB(0x243e56),RGB(0x98afc8),clock*.02f);
            volumes.Column(true,axis,foot,root+drop*.89f,radius,lean*-1,0,power,clock,pixel);
            // Descending curtains feed a radially spreading cold pool. Front
            // radius follows the same signed outflow envelope as the wind field.
            for(int i=0;i<4;i++){
                float t=Wrap(clock*(.095f+.075f*speed)+i*.25f);
                float y=root-drop*t;
                float x=axis-lean*(1-t);
                float a=power*Mathf.Sin(t*Mathf.PI);
                volumes.Puff(VolumeClouds.Drift,x,y,radius*(1.4f+.84f*t),drop*.54f,lean*.18f,
                    a*.39f,RGB(0x93aab9),RGB(0x566c7f),t);
            }
            float outflow=Mathf.Min(radius*.61f,drop*.6f);
            volumes.Puff(VolumeClouds.Roll,axis,foot+outflow*.43f,radius*4.8f,outflow*1.3f,
                0,power,RGB(0xbacee0),RGB(0xf5fbff),clock*.06f);
            for(int side=-1;side<=1;side+=2)for(int j=0;j<7;j++){
                float t=Wrap(clock*(.055f+.07f*speed)+j/7f);
                float x=axis+side*(radius*.22f+Mathf.Min(radius*4,cellSize*.17f/span)*t);
                float h=outflow*(.76f+.64f*Cell(id,j,side));
                float a=power*Ramp(0,.14f,t)*(1-Ramp(.66f,1,t));
                if(j%2==0)volumes.Puff(VolumeClouds.Cumulus,x,foot+h*.35f,h*2.15f,h*1.26f,
                    -side*h*.37f,a,RGB(0x8a9eb1),RGB(0xfcffff),t);
                volumes.Puff(VolumeClouds.Drift,x,foot+h*.41f,radius*(.88f+.53f*t),h,
                    -side*h*.49f,a,RGB(0x9cadbc),RGB(0xd3e4ee),t);
            }
        }
        void Funnel(Weather w,float span,float height,float strength,int budget,int id){
            float phase=this.phase+Cell(155,id,0)*6.283f;
            if(w.Funnel<.025f)return;
            var p=w.Pattern;
            float axis=-p.CoreDistance/span;
            if(Mathf.Abs(axis)>aspect*.6f+4*p.SpinRadius/span)return;
            // Keep the condensation column legible until its core is sub-pixel.
            float baseWidth=Mathf.Max(3.25f*pixel,p.SpinRadius/span);
            float mid=Ramp(560,3600,span);
            float y0=(p.Foot-height)/span;
            float cloudBase=w.CloudBase;
            float y1=y0+cloudBase/span;
            y1=Mathf.Max(y0+.01f,y1);
            if(y0>.56f||y1+Mathf.Max(1200,w.CloudTop-cloudBase)/span<-.65f)return;
            bool water=p.Form==FunnelType.Water;
            bool rope=p.Form==FunnelType.Rope||p.Form==FunnelType.Land||water;
            float a0=strength*w.Funnel,wide=Mathf.Min(1.24f,baseWidth);
            Color darkCore=RGB(0x172236),glow=water?RGB(0xe0effa):RGB(0x99aec1);
            float cap=Mathf.Min(.18f,640/span);
            float capWidth=Mathf.Min(1.1f,wide*5+Mathf.Min(.28f,1850/span));
            // Share the exact bent funnel tip with the wall cloud. The lower
            // lip overlaps the last funnel slices even at minimum camera distance.
            float tip=axis+wide*(.38f+.17f*Mathf.Sin(5+phase*1.02f)*(rope?2:.46f));
            float lip=Mathf.Max(cap,Mathf.Min(.85f,150/span));
            float canopy=Mathf.Max(capWidth,Mathf.Min(5,1800/span));
            for(int j=-3;j<=3;j++){
                float q=Cell(id,j,82);
                float x=tip+canopy*j*.14f;
                float y=y1+lip*(.39f+.07f*j*j+.12f*q);
                back.Quad(Mist,x,y,canopy*.92f,lip*2.1f,Tint(darkCore,.86f*a0),Tint(glow,.75f*a0));
                back.Quad(j+3==6?1:j+3,x,y+.18f*lip,canopy*.85f,lip*1.95f,Tint(darkCore,.69f*a0),Tint(glow,.74f*a0));
            }
            back.Stamp(Mist,tip,y1,capWidth,lip*1.22f,Tint(darkCore,.92f*a0));
            if(mid>.001f){
                // One ground-anchored parent cell. Dark inflow base, illuminated
                // updraft turrets, downwind anvil and rain shaft on the opposite flank.
                float a=mid*a0,unit=1/span;
                float rise=Mathf.Clamp(w.CloudTop-cloudBase,1400,4750)*unit;
                Color baseColor=RGB(0x243449),sideColor=RGB(0x52677e),sun=RGB(0xc4d2df);
                float width=unit*(rope?4500:6500);
                back.Quad(Mist,axis+width*.24f,(y0+y1)*.5f,width*.49f,(y1-y0)*1.9f,
                    Tint(sideColor,.35f*a),Tint(baseColor,.8f*a));
                for(int j=0;j<4;j++){
                    float k=j/3f;
                    back.Quad(Mist,axis+width*.083f*k,y1+rise*(.16f+k*.52f),
                        width*(1.24f-.21f*k),rise*.76f,Tint(baseColor,.84f*a),Tint(sideColor,.85f*a));
                }
                for(int j=0;j<14;j++){
                    float f=(j-6.5f)/14;
                    float q=Cell(77,j,5);
                    float r=(.31f+.14f*q)*width;
                    float y=y1+rise*(.73f-.68f*f*f+.095f*q);
                    float sx=axis+width*(f+.107f);
                    back.Quad(Mist,sx,y-.085f*rise,r*1.56f,r*1.33f,Tint(sideColor,.83f*a),Tint(sun,.74f*a));
                    back.Quad(j%6,sx,y,r*1.6f,r*.57f,Tint(sideColor,.36f*a),Tint(sun,.48f*a));
                    back.Quad(j%6,sx-width*.09f,y-.34f*rise,r*1.82f,r*.49f,Tint(baseColor,.51f*a),Tint(sideColor,.61f*a));
                    back.Stamp(Mist,axis+f*width,y1+.032f*rise,r*1.2f,cap*(.89f+q),Tint(baseColor,.53f*a));
                }
                back.Quad(Mist,axis+width*.24f,y1+rise*.85f,width*1.91f,rise*.36f,Tint(sideColor,.75f*a),Tint(sun,.76f*a));
                back.Quad(Veil,axis+width*.24f,y1+rise*.88f,width*1.82f,rise*.33f,Tint(sideColor,.54f*a),Tint(sun,.6f*a));
                back.Stamp(Mist,axis,y1,capWidth*1.35f,cap*.78f,Tint(darkCore,a));
            }
            volumes.Column(false,axis,y0,y1+lip*.39f,wide,tip-axis,p.Form,a0,phase,pixel);
            volumes.Puff(VolumeClouds.Cumulus,tip,y1+lip*.27f,canopy*1.65f,lip*2.45f,0,
                a0,RGB(0x354961),RGB(0xa4b4c8),phase*.05f);
            float plume=Mathf.Max(pixel*4,Mathf.Min(wide*.93f,(y1-y0)*.22f));
            volumes.Puff(VolumeClouds.Roll,axis,y0+plume*.4f,wide*4.55f,plume*1.53f,0,
                a0,water?RGB(0x96b6c7):RGB(0x735848),water?RGB(0xf4fcff):RGB(0xc9b9a7),phase*.09f);
            for(int j=0;j<6;j++){
                float f=Wrap(phase*.34f+j/6f);
                float a=phase*1.84f+j*2.4f;
                volumes.Puff(VolumeClouds.Drift,axis+wide*(1.34f-.68f*f)*Mathf.Sin(a),y0+plume*(.2f+f),
                    wide*(1.44f-.56f*f),plume*(.54f+.73f*f),wide*.27f*Mathf.Cos(a),
                    a0*(1-f)*.76f,water?RGB(0xace0ef):RGB(0x88654b),glow,f);
            }
            for(int i=0;i<21;i++){
                float f=i/21f;
                float q=Mathf.Sin(f*22+phase*2);
                back.Stamp(Mist,axis+q*wide*.71f,y0+f*wide*.24f,wide*(.83f+.53f*q),wide*.38f,
                    Tint(water?glow:RGB(0x756e62),a0*(1-f)*.7f));
            }
        }
        // Resolve a radial section in storm coordinates. Anchor the cloud base at
        // the wind maximum. The upper wall flares away from the calm eye.
        internal static float Limit(Climate zone)=>zone==Climate.Temperate?9.94f:8.8f;
        internal static float WallFade(float zoom)=>1-Ramp(5.35f,9.94f,zoom);
        internal static float Organized(Pattern p){
            return Clamp(p.TCWeight)*Ramp(Scale.MaxWind(5),Scale.MaxWind(6),p.CloudPeak);
        }
        static float Section(float zoom)=>Ramp(.45f,1.4f,zoom);
        void Cyclones(Snapshot f,double a,double radius,float terrain,float agl,float span,float section){
            var world=f.Choice.World;
            if(world==null)return;
            world=world.Until(f.Time);
            float dt=(float)(f.Time-world.Time);
            foreach(var b in world.Items){
                if(b.Broad!=Large.Typhoon||b.Grade<6)continue;
                float d=world.Offset(b,f.Time,a);
                float extent=aspect*span*.56f;
                if(Math.Abs(d)>extent+b.Radius)continue;
                float strength=Clamp(b.Weight(dt))*section;
                if(strength<.01f)continue;
                for(int sign=-1;sign<=1;sign+=2){
                    // SFS screen right is decreasing longitude.
                    for(int i=0;i<19;i++){
                        if(i>0&&strength<.06f)break;
                        float r=.18f+i*.034f;
                        float arc=sign*r*b.Radius-d;
                        if(Math.Abs(arc)>extent+b.Radius*(i==0?.26f:.095f))continue;
                        double phi=arc/radius;
                        var surface=f.Grid.At(a-phi,out float groundM);
                        var w=f.Read(a-phi,groundM+10,10,surface);
                        var p=w.Pattern;
                        float alpha=strength*Organized(p)*w.Cover*(1-Clamp(p.Eye));
                        if(alpha<.012f)continue;
                        float floor=(groundM-terrain-agl-(float)(radius*(1-Math.Cos(phi))))/span;
                        float y=floor+w.CloudBase/span,h=(w.CloudTop-w.CloudBase)/span;
                        if(y+h*1.2f<-.55f||floor>.6f||h<=0)continue;
                        float x=arc/span,scale=b.Radius/span;
                        float q=Cell(b.Id,i,sign+9);
                        if(i==0){
                            WallSection(x,y,h,floor,scale,sign,alpha*Clamp(p.Wall),w,b.Id);
                            continue;
                        }
                        float band=Clamp(p.Bands)*Ramp(.19f,.28f,r);
                        float wet=alpha*band*Ramp(.06f,.28f,strength);
                        if(wet<.015f)continue;
                        float width=scale*(.072f+.027f*q);
                        float lean=sign*Math.Min(width*.33f,h*.3f);
                        volumes.Puff(VolumeClouds.Turret,x+lean*.5f,y+h*.43f,width,h*1.36f,lean,
                            wet*.76f,RGB(0x334862),RGB(0xf1f7ff),q);
                        volumes.Puff(VolumeClouds.Sheet,x+lean,y+h*.85f,width*1.7f,h*.31f,lean*.36f,
                            wet*.32f,RGB(0x8396ae),white,q);
                        back.Quad(Mist,x,floor+h*.31f,width,h*1.18f,Tint(RGB(0x2c405b),wet*w.Rain),Tint(RGB(0x8095a8),wet));
                    }
                }
            }
        }
        void WallSection(float x,float y,float h,float floor,float scale,int sign,float opacity,Weather w,int id){
            if(opacity<.01f)return;
            float intense=Ramp(Scale.MaxWind(6),Scale.MaxWind(7),w.Pattern.CloudPeak);
            float extreme=Ramp(Scale.MaxWind(7),Scale.MaxWind(8),w.Pattern.CloudPeak);
            float width=scale*(.163f-.035f*intense+.032f*extreme);
            float tilt=sign*Math.Min(h*(.62f-.34f*intense),scale*.078f);
            float baseX=x+sign*width*.075f;
            Color shadow=Color.Lerp(RGB(0x374861),RGB(0x192941),extreme);
            Color mid=RGB(0x8295ae),rim=RGB(0xf1f7ff);
            float rain=opacity*w.Rain;
            // A continuous, shaded interior below the illuminated turrets.
            for(int j=0;j<5;j++){
                float t=j*.21f;
                float cx=baseX+tilt*t*t;
                back.Quad(Mist,cx,y+h*t,width*1.68f,h*.85f,
                    Tint(shadow,opacity*.95f),Tint(Color.Lerp(mid,rim,t),opacity*.87f));
                volumes.Puff(VolumeClouds.Cumulus,cx,y+h*(t+.06f),width*1.14f,h*.58f,
                    tilt*t*.64f,opacity*.82f,Color.Lerp(shadow,mid,t*t),Color.Lerp(mid,rim,t),Cell(id,j,12+sign));
            }
            float fine=Ramp(.05f,.42f,opacity);
            for(int j=-3;j<=3;j++){
                float q=Cell(id,j+3,5+sign);
                float r=j/3f;
                float jitter=Cell(id,j+31,sign+16);
                float breathe=Mathf.Sin(phase*.18f+6.28f*q);
                float cx=baseX+width*(r*.41f+.087f*(jitter-.5f)+.019f*breathe);
                float rise=h*(.83f+.21f*q-.095f*r*r+.035f*breathe);
                float shear=tilt*(.58f+.73f*jitter);
                var lit=Color.Lerp(mid,rim,.65f+.33f*q);
                volumes.Puff(VolumeClouds.Turret,cx+shear*.46f,y+rise*.54f,width*(.42f+.26f*q),rise*1.37f,
                    shear,opacity*.46f*fine,shadow,lit,q);
                volumes.Puff(VolumeClouds.Cumulus,cx+shear,y+rise*.95f,width*.43f,h*(.25f+.2f*q),
                    tilt*.14f,opacity*.93f,mid,rim,q);
                float shaft=y-floor+h*(.29f+.21f*q);
                back.Quad(Mist,cx,floor+shaft*.35f,width*.48f,shaft*1.74f,
                    Tint(shadow,rain*.94f),Tint(mid,rain*.58f));
            }
            // Stagger turbulent lobes across the wall, with no frame-random noise.
            float detail=Ramp(.08f,.23f,Math.Min(width,h))*Ramp(.08f,.45f,opacity);
            for(int j=0;j<23;j++){
                float layer=j<8?1:detail*Ramp(.26f,.46f,width);
                if(layer<.02f)break;
                float u=Cell(id,j+32,sign+46),v=Cell(id,j+36,sign+73);
                float t=.16f+.77f*Cell(id,j+132,sign+81);
                float pulse=Mathf.Sin(phase*.24f+v*6.28f);
                float xx=baseX+width*(u-.5f)*.91f+tilt*t*t;
                float yy=y+h*(t+.022f*pulse);
                float size=Math.Min(h*.62f,width*.32f)*(.4f+.72f*v);
                volumes.Puff(VolumeClouds.Cumulus,xx,yy,size*1.54f,size*.86f,sign*size*.17f,
                    opacity*layer*(.21f+.35f*v),Color.Lerp(shadow,mid,t*t),
                    Color.Lerp(mid,rim,t),u);
            }
            float spread=width*(1.43f+.74f*intense+.4f*extreme);
            float outX=baseX+tilt+sign*spread*.35f;
            for(int j=0;j<6;j++){
                float q=Cell(id,j,23+sign);
                float u=j/6f;
                volumes.Puff(VolumeClouds.Cumulus,baseX+tilt+sign*spread*(u-.14f),
                    y+h*(.94f-.13f*u+.096f*q),width*(.45f+.42f*q),h*(.24f-.12f*u),
                    sign*width*.08f,opacity*(.89f-.59f*u),mid,rim,u);
            }
            volumes.Puff(VolumeClouds.Sheet,outX,y+h*.89f,spread,h*.24f,tilt*.45f,opacity*.63f,mid,rim,.2f);
            back.Stamp(Veil,outX,y+h*.92f,spread,h*.27f,Tint(rim,opacity*.7f));
            volumes.Puff(VolumeClouds.Drift,x,floor+(y-floor)*.5f,width,h*.25f,0,rain*.65f,shadow,mid,.46f);
        }
        void RainBands(Snapshot f,double a,double radius,float agl,float span,float zoom,int budget){
            float blend=fade*Ramp(.24f,1.4f,zoom)*(1-Ramp(4,8.6f,zoom));
            if(blend<.005f)return;
            int half=budget==0?10:budget==1?15:21;
            float step=aspect*.54f/half;
            // Sample each screen column along the curved surface. The clear
            // eye must stay open even if its two walls are visible together.
            for(int j=-half;j<=half;j++){
                float x=j*step;
                double phi=x*span/radius;
                var w=f.Column(a-phi);
                var shape=CloudProfile.From(w);
                float mass=Mathf.Max(w.Rain,Mathf.Max(w.Snow,w.Dust));
                if(mass<.04f && shape.Layer+shape.Lens<.03f)continue;
                float floor=(-agl-(float)(radius*(1-Math.Cos(phi))))/span;
                float top=floor+Mathf.Min(1.5f,w.CloudTop/span);
                if(floor>.56f||top<-.55f)continue;
                float baseY=floor+w.CloudBase/span;
                float thickness=top-baseY;
                if(thickness<=0)continue;
                float noise=Cell(f.Seed,(int)Math.Floor((a-phi)*radius/1700),11);
                float sheet=blend*shape.Layer*shape.Amount*(1-shape.Lens);
                if(sheet>.01f){
                    // Build one continuous low deck at the physical condensation
                    // level. Only the precipitation shaft continues to the floor.
                    Color underside=Color.Lerp(RGB(0x93aabe),RGB(0x485c74),w.Rain);
                    Color rim=Color.Lerp(RGB(0xe5edf6),RGB(0xaabccd),w.Rain);
                    float y=baseY+thickness*(.44f+.08f*noise);
                    back.Quad(Mist,x,y,step*5.4f,thickness*1.55f,Tint(underside,sheet*.58f),Tint(rim,sheet*.51f));
                    back.Stamp(Veil,x,baseY+thickness*.13f,step*5.6f,thickness*.56f,Tint(underside,sheet*.39f));
                    back.Stamp(Mist,x,top-thickness*.18f,step*4.7f,thickness*(.51f+.24f*noise),Tint(rim,sheet*.32f));
                }
                if(shape.Lens>.02f){
                    float wave=blend*shape.Lens*shape.Amount;
                    float y=baseY+thickness*.45f;
                    back.Quad(Mist,x,y,step*5.6f,thickness*1.42f,Tint(RGB(0x73889e),wave*.54f),Tint(white,wave*.75f));
                    back.Stamp(Veil,x,y+thickness*.36f,step*6f,thickness*.34f,Tint(white,wave*.68f));
                }
                if(mass<.04f)continue;
                float wall=w.Pattern.Wall;
                float amp=(1-.76f*Organized(w.Pattern)*Section(zoom)*wall)*blend*mass*(.34f+.31f*wall+.23f*w.Storm);
                Color color=w.Dust>.25f?RGB(0xb28860):w.Snow>.25f?RGB(0xc2d2dc):RGB(0x425877);
                float h=Mathf.Lerp(baseY,top,shape.Tower)-floor;
                float bend=Mathf.Clamp(w.Wind*.00026f,-step,step);
                float cap=floor+h-h*(.07f+.05f*Mathf.Sin(j*2.41f+phase*.15f));
                // Broader overlapping shafts, tilted by the actual local flow.
                float variation=Mathf.Sin(j*2.17f+phase*.21f);
                float dx=bend*.85f+step*.13f*variation;
                back.Brush(Mist,new Vector2(x,floor+h*.5f),new Vector2(-dx,h*.84f),
                    step*(2.7f+.18f*variation)/(h*.84f),Tint(color,amp*.52f));
                back.Stamp(Mist,x+step*.36f*variation,floor+h*.13f,step*5.1f,h*.54f,Tint(color,amp*.34f));
                back.Quad(Mist,x+bend,cap-h*.23f,step*3.8f,h*.97f,Tint(color,amp*.86f),Tint(RGB(0xb7c9df),amp*.64f));
                if(shape.Tower>.04f){
                    back.Stamp(Math.Abs(j)%6,x+bend,cap,step*4.2f,Mathf.Min(step*1.5f,h*.37f),Tint(RGB(0xe2edf7),amp*.74f*shape.Tower));
                    if(shape.Line>.1f)
                        back.Stamp(Mist,x+bend,baseY+thickness*.065f,step*5.7f,thickness*.245f,Tint(RGB(0x253e59),blend*.46f*shape.Line));
                }
            }
        }
        void Haze(Weather w,float span,float flash,int budget)
        {
            float dust=w.Dust, fog=w.Fog, rain=w.Rain;
            Color tone=Color.Lerp(RGB(0xb6c8d7),RGB(0x38455e),w.Shade);
            tone=Color.Lerp(tone,RGB(0xe7eff5),Mathf.Max(fog,w.Snow*.65f));
            tone=Color.Lerp(tone,RGB(0xd79250),dust);
            float spray=1-Mathf.Exp(-12*w.SprayBeta);
            tone=Color.Lerp(tone,RGB(0xb6c9d1),spray*.68f);
            float inside=w.Inside;
            float range=w.Visibility;
            float veil=(1-Mathf.Exp(-3*(120+.28f*span)/range))*(1-Ramp(5500,24000,range));
            float mask=fade*(1-Ramp(5500,24000,range));
            if(mask>.005f){
                float r0=0,opacity0=0;
                float edge=.55f*Mathf.Sqrt(1+aspect*aspect);
                float limit=Mathf.Min(edge,range*1.5f/span);
                float stretch=1+.42f*spray;
                float opacityMax=mask*(.94f+.06f*spray);
                for(int j=1;j<=12;j++){
                    float r=limit*j*j/144f;
                    float opacity1=opacityMax*(1-Mathf.Exp(-Weather.ContrastDepth*r*span/range));
                    front.OpticalRing(r0,r,stretch,Tint(tone,opacity0),Tint(tone,opacity1));
                    r0=r;opacity0=opacity1;
                }
                if(limit<edge)front.OpticalRing(limit,edge,stretch,Tint(tone,opacity0),Tint(tone,opacityMax));
                if(spray>.02f){
                    for(int k=0;k<22;k++){
                        float x=(Wrap(k*.618f+drift*(2+k%3))-.5f)*(aspect+1.6f);
                        float y=Wrap(k*.413f+phase*.061f)*1.24f-.62f;
                        front.Stamp(Mist,x,y,1.42f,.12f+.09f*(k%4),
                            Tint(k%3==0?RGB(0x657887):RGB(0xf5fafa),.23f*spray*fade));
                    }
                }
            }
            float amount=fade*Mathf.Min(.47f,.11f*w.Shade+.31f*veil);
            front.Quad(Solid,0,0,7,3,Tint(tone,amount*1.25f),Tint(tone,amount*.52f));
            if(flash>.005f)front.Stamp(Solid,0,0,7,3,Tint(RGB(0xe2f4ff),.18f*flash*fade));
            float opacity=fade*Mathf.Min(.64f,veil*.34f+fog*.2f+dust*.19f+inside*.21f+rain*.1f+w.Snow*.12f);
            if(opacity<.01f)return;
            int n=budget==0?5:budget==1?8:11;
            for(int i=0;i<n;i++)
            {
                float k=Wrap(i*.524f+.19f);
                float x=Wrap(i*.618f+.25f+(drift*(i%3+2)*2-scroll*3)/5)*5-2.5f;
                float y=Mathf.Max(-.38f,ground)+.03f+k*k*.53f+.047f*Mathf.Sin(i+phase*.29f);
                front.Stamp(Mist,x,y,1.98f-k*.38f,.35f+k*.48f,Tint(tone,opacity*(1-k*.42f)));
            }
        }
        void Precipitation(Weather w,float vx,float vy,float dt,int budget,float near)
        {
            float snow=w.Snow,dust=w.Dust,rain=w.Rain;
            int style=snow>rain && snow>dust ? 1 : dust>rain ? 2:0;
            float strength=Mathf.Max(rain,Mathf.Max(snow,dust));
            if(strength<.01f)return;
            float density=(budget==0?240:budget==1?520:900)*(style==1?.67f:style==2?.48f:1);
            int n=Mathf.Min(particles.Length,(int)(density*strength*near*Mathf.Clamp(aspect*.63f,.7f,1.2f)));
            float width=aspect+.36f;
            float flow=w.Wind*(style==2?.046f:style==0?.048f:.023f)-vx;
            float fall=(style==1?.187f:style==2?.045f:1.28f)+vy;
            for(int i=0;i<n;i++)
            {
                ref Particle p=ref particles[i];
                float depth=.48f+p.size*.82f;
                float dx=flow*depth,dy=-fall*depth;
                if(style!=0) {
                    dx+=.058f*Mathf.Sin(p.phase+phase*1.42f);
                    dy+=.049f*Mathf.Cos(p.phase+phase*1.12f);
                }
                p.x=Wrap(p.x+dt*dx/width);p.y=Wrap(p.y+dt*dy/1.28f);
                float x=(p.x-.5f)*width, y=(p.y-.5f)*1.28f;
                if(y<ground-.018f*p.size || Mathf.Abs(x)>.5f*aspect+.1f)continue;
                float a=(.17f+.57f*p.size)*near*Ramp(0,.22f,strength);
                if(w.Hail>.05f && p.size<w.Hail*.72f)
                {
                    float d=.0037f+.0031f*p.size;
                    front.Line(Drop,x,y,-dx*.007f,-dy*.012f,d*.71f,RGB(0xe3f3ff,a*.66f));
                    front.Stamp(Flake,x,y,d,d,RGB(0xeffaff,a));
                }
                else if(style==0)
                {
                    float duration=(.014f+.018f*p.size)*Mathf.Min(1,2.2f/Mathf.Max(.1f,Mathf.Abs(dx)));
                    front.Line(Drop,x,y,-dx*duration,-dy*duration,Mathf.Max(pixel*1.45f,.00135f)*depth,RGB(w.Ice>.26f?0xf0fdff:0xd6eeff,a*.69f));
                    if (budget>0 && ground>-.51f && y-ground<.012f && p.size>.5f)
                        front.Stamp(Halo,x,ground,.013f,.004f,Tint(white,a));
                }
                else if(style==1)
                {
                    float size=(.0017f+.0046f*p.size*p.size);
                    front.Stamp(p.size>.84f?Halo:Flake,x,y,size,size,Tint(white,a*1.3f));
                }
                else front.Line(Drop,x,y,-dx*.022f,-dy*.022f,pixel*2,RGB(0xffda91,a*.71f));
            }
        }
        bool Flash(Weather w,bool enabled,float dt)
        {
            if(!enabled || w.Storm<.28f) { age=10;wait=1.8f;return false; }
            age+=dt; wait-=dt*w.Storm;
            if(wait>0)return false;
            age=0;wait=5+Next()*10;
            lightX=(Next()>.5f?-1:1)*aspect*(.16f+.22f*Next());
            bolt[0]=new Vector2(lightX,.46f); bolt[32]=new Vector2(lightX+Next()*.34f-.17f,Mathf.Max(ground,-.68f));
            for(int step=16;step>0;step/=2)
                for(int j=step;j<32;j+=step*2)
                    bolt[j]=(bolt[j-step]+bolt[j+step])*.5f+new Vector2((Next()-.5f)*.015f*step,(Next()-.5f)*.006f*step);
            return true;
        }
        void Lightning(Weather w)
        {
            float a=(1-Ramp(.07f,.42f,age))*w.Storm*fade;
            back.Stamp(Halo,lightX,.43f,.82f,.52f,RGB(0xe2edff,a*.65f));
            for(int j=0;j<32;j++)
            {
                Vector2 p=bolt[j],d=bolt[j+1]-p;
                back.Stamp(Halo,p.x,p.y,.114f,.123f,RGB(0xa7c6ff,a*.19f));
                back.Line(Solid,p.x,p.y,d.x,d.y,.008f,RGB(0xa6c9ff,a*.28f));
                back.Line(Solid,p.x,p.y,d.x,d.y,.0027f,RGB(0xffffff,a));
                if(j%7==1)
                {
                    for(int k=0;k<6;k++)
                    {
                        float dx=.017f*Mathf.Sin(j+k*4)+.012f*(j%2==0?-1:1);
                        back.Line(Solid,p.x,p.y,dx,-.016f,.001f,RGB(0xc2e1ff,a*(6-k)*.12f));
                        p+=new Vector2(dx,-.016f);
                    }
                }
            }
        }
    }
}










