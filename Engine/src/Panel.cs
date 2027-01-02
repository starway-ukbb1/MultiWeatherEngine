using System;
using System.Collections.Generic;
using SFS.Input;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace MultiWeatherEngine
{
    // Registers a real SFS touch target over the open panel, so clicks cannot stage or select parts.
    internal sealed partial class Panel : I_Touchable, IDisposable
    {
        readonly WeatherController app;
        readonly List<int> priority=new List<int>{1000000};
        static readonly string[] labels={"自动","晴朗","多云","阴天","降雨","雷暴","降雪","浓雾","沙尘"};
        static readonly string[] levels={"自适应","节能","均衡","精细"};
        static readonly Color ink=Hex(0x101f30), muted=Hex(0x9fb7c9), bright=Hex(0xeff8ff),
            green=Hex(0x77ead6), dim=Hex(0x20364a), border=Hex(0x345068);
        Options o => app.settings;
        Canvas canvas;
        Sprite disc;
        RectTransform shapes,words;
        readonly List<Image> images=new List<Image>(48);
        readonly List<Text> texts=new List<Text>(48);
        int usedImages,usedTexts;
        Vector2 click,mouse;
        bool clicked;
        Font font;
        Texture2D circle;
        Rect region;
        float scale,refresh;
        bool visible,resume;

        readonly ForecastPopup forecast;
        internal void ForecastToggle()=>forecast.Toggle();
        internal void ForecastKey(bool details){if(details)forecast.Details();else forecast.Toggle();}
        float Height=>page==0?384:665;
        static string RangeText(float m)=>m<10?m.ToString("0.0")+"m":m<1000?m.ToString("0")+"m":(m*.001f).ToString("0.0")+"km";
        string Track(){
            var pin=app.choice.World?.Find(tracked)??default;
            if(pin.Id!=0)return "#"+pin.Id+" "+NameOf(pin)+"  "+Direction(pin);
            var p=app.current.Pattern;
            if(p.SpinRadius>0 && app.current.Funnel>.04f){
                float d=p.CoreDistance;
                string eta=Math.Abs(p.TrackSpeed)<.5?"缓移":(d*p.TrackSpeed<0?"靠近 ":"远离 ")+Math.Abs(p.TrackSpeed).ToString("0.0")+" m/s";
                if(Mathf.Abs(d)<p.SpinRadius)eta="位于涡核";
                return "龙卷在"+(d>0?"左侧 ":"右侧 ")+Mathf.RoundToInt(Mathf.Abs(d))+" m   "+eta;
            }
            if(p.Large==Large.Typhoon && p.Grade>=3){
                double a=p.Center-app.angle;
                double d=Math.Atan2(Math.Sin(a),Math.Cos(a))*app.planet.Radius;
                string region=p.Eye>.55f?"风眼":p.Wall>.53f?"眼墙":"外围";
                string centre=Math.Abs(d)<50?"中心":(d>0?"中心左 ":"中心右 ")+(Math.Abs(d)*.001).ToString("0.0")+" km";
                if(groundRange<500 && app.above>3)
                    return region+" "+centre.Replace("中心","").Replace(" km","km")+"  本地"+RangeText(app.current.Visibility)+" 地面"+RangeText(groundRange);
                return region+" · "+centre+" · 能见度 "+RangeText(app.current.Visibility);
            }
            if(p.LocalCount+p.BroadCount>0)return "本地覆盖    环流 "+p.BroadCount+"    中尺度 "+p.LocalCount+(p.Merge>.01f?"    合并中":"   "+app.current.Hazard);
            return app.current.Hazard!=""?app.current.Hazard:"垂直气流  "+app.current.Vertical.ToString("+0.0;-0.0;0.0")+" m/s";
        }
        void InsertButtons(float y){
            if(Button(app.zone==Climate.Arid?"添加尘暴":app.zone==Climate.Hot?"添加重力波":"添加对流单体",19,y,161,33)){
                app.Systems(o.large,(int)(app.zone==Climate.Arid?Meso.Haboob:app.zone==Climate.Hot?Meso.MountainWave:Meso.Cell));
            }
            if(app.zone!=Climate.Temperate){
                if(Button("添加急流",187,y,164,33))app.Systems((int)Large.Jet,(int)Meso.LowJet);
                return;
            }
            if(Button("添加随机龙卷",187,y,164,33)){
                app.Systems(o.large,(int)Meso.Tornado);
            }
        }
        int page;
        string reading="",metrics="",caption="",wind="",quality="",strength="",sound="";
        Mode kind;
        float lastWind,lastRange,groundRange;
        internal bool open { get; private set; }
        public Panel(WeatherController app) {this.app=app;forecast=new ForecastPopup(app);}
        internal void Toggle()
        {
            if(resume){resume=false;return;}
            if(open) { Close(); return; }
            open=true;refresh=-1;TouchElements.AddElement(this);
        }
        internal void Close()
        {
            if(!open)return;
            open=false;dragging=false;pending=0;clicked=false;page=0;confirmUntil=0;refresh=-1;TouchElements.RemoveElement(this);
        }
        internal void Update(bool active)
        {
            if(active&&!canvas)Initialize();
            forecast.Update(active,disc);
            if(!active&&open){TouchElements.RemoveElement(this);open=false;resume=true;clicked=false;}
            if(active&&resume){resume=false;open=true;TouchElements.AddElement(this);refresh=-1;}
            visible=active && (open || (o.hud && o.enabled && app.inAir && app.height<app.planet.AtmosphereHeightPhysics*.66));
            if(!visible){if(canvas && canvas.enabled)canvas.enabled=false;return;}
            if(!canvas.enabled){canvas.enabled=true;refresh=-1;}
            float currentScale=Mathf.Clamp(Mathf.Min(Screen.width/1160f,Screen.height/740f),.55f,1.55f);
            if(scale!=currentScale){refresh=-1;scale=currentScale;}
            if(scope!=app.grid){scope=app.grid;ResetManager();}
            if(open)DragHeader(new Vector2(Input.mousePosition.x,Screen.height-Input.mousePosition.y)/scale,Input.GetMouseButtonDown(0),Input.GetMouseButton(0));
            else dragging=false;
            bool tracking=tracked!=0 || app.current.Funnel>.04f || app.current.Pattern.Large==Large.Typhoon&&app.current.Pattern.Grade>=3;
            Rect nextRegion=open?new Rect(forecast.OnLeft?Screen.width/scale-392:22,Mathf.Max(6,(Screen.height/scale-665)*.5f),370,Height)
                       :new Rect(18,108,248,tracking?64:38);
            if(open&&placed)nextRegion.position=new Vector2(Mathf.Clamp(anchor.x,0,Mathf.Max(0,Screen.width/scale-370)),Mathf.Clamp(anchor.y,0,Mathf.Max(0,Screen.height/scale-Height)));
            if(region!=nextRegion){region=nextRegion;refresh=-1;}
            if(Time.unscaledTime<refresh && (!tracking ||
                (Mathf.Abs(app.current.Wind-lastWind)<5 && Mathf.Abs(app.current.Visibility-lastRange)<.08f*lastRange)))return;
            if(tracked!=0&&(app.choice.World?.Find(tracked).Id??0)==0)tracked=0;
            lastWind=app.current.Wind;lastRange=app.current.Visibility;
            if((tracking||open)&&app.inAir&&o.enabled)groundRange=app.Observer().Visibility;
            refresh=Time.unscaledTime+(tracking?.1f:.35f);
            var w=app.current;
            kind=w.Kind;
            wind=Mathf.Abs(w.Wind)<.05f?"静风":(w.Wind<0?"←  ":"→  ")+Mathf.Abs(w.Wind).ToString("0.0")+" m/s";
            reading=w.Graded;
            if(!open){Draw();return;}
            caption=!o.enabled?"系统已关闭":!app.inAir?"无可用大气":app.planet.codeName+"   /   "+(o.mode!=0?"手动预设":app.choice.World==null?"自动演变":"全球  大 "+app.choice.World.BigCount+"   中 "+app.choice.World.SmallCount);
            metrics=o.enabled && app.inAir ? "离地 "+app.above.ToString("0")+" m     "+w.Temperature.ToString("0")+" °C     云量 "+Mathf.RoundToInt(app.column.Cover*100)+"%"+(app.zone==Climate.Temperate?"  "+CloudProfile.From(app.column).Form:"") : " ";
            quality=o.quality==0 ? "自适应 · "+levels[app.budget+1] : levels[o.quality];
            strength="风力  "+Mathf.RoundToInt(o.windStrength*100)+"%";
            sound="音量  "+Mathf.RoundToInt(o.volume*100)+"%";
            Draw();
        }
        static Color Hex(int n,float a=1)=>new Color(((n>>16)&255)/255f,((n>>8)&255)/255f,(n&255)/255f,a);
        void Initialize()
        {
            font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","SimHei","Arial"},17);
            var root=new GameObject("MultiWeatherEngine UI",typeof(RectTransform),typeof(Canvas));
            root.transform.SetParent(app.transform,false);
            canvas=root.GetComponent<Canvas>();
            root.AddComponent<CanvasGroup>().blocksRaycasts=false;
            canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder=31000;
            shapes=Group("Weather",root.transform);
            words=Group("Data",root.transform);
            circle=new Texture2D(32,32,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            for(int y=0;y<32;y++) for(int x=0;x<32;x++)
                circle.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(15.8f-Vector2.Distance(new Vector2(x,y),new Vector2(15.5f,15.5f)))));
            circle.Apply(false,true);
            disc=Sprite.Create(circle,new Rect(0,0,32,32),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect,
                new Vector4(15,15,15,15));
        }
        static RectTransform Group(string name,Transform parent)
        {
            var item=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            item.SetParent(parent,false);
            item.anchorMin=item.anchorMax=item.pivot=new Vector2(0,1);
            return item;
        }
        void Place(Graphic g,float x,float y,float w,float h,Color color)
        {
            g.enabled=true;g.color=color;
            var r=g.rectTransform;
            r.anchoredPosition=new Vector2(Mathf.Round((region.x+x)*scale),-Mathf.Round((region.y+y)*scale));
            r.sizeDelta=new Vector2(Mathf.Max(1,Mathf.Round(w*scale)),Mathf.Max(1,Mathf.Round(h*scale)));
        }
        void Box(float x,float y,float w,float h,Color c,float radius=0)
        {
            if(usedImages==images.Count)
            {
                var g=Group("Shape",shapes).gameObject.AddComponent<Image>();
                g.raycastTarget=false; images.Add(g);
            }
            var image=images[usedImages++];
            image.sprite=radius>0?disc:null;
            image.type=radius>0?Image.Type.Sliced:Image.Type.Simple;
            if(radius>0)image.pixelsPerUnitMultiplier=15f/(scale*radius);
            Place(image,x,y,w,h,c);
        }
        void Dot(float x,float y,float r,Color c)
        {
            Box(x-r,y-r,r*2,r*2,c,r);
        }
        void Text(string s,float x,float y,float w,float h,int size,Color color,bool center=false)
        {
            if(usedTexts==texts.Count)
            {
                var g=Group("Label",words).gameObject.AddComponent<UnityEngine.UI.Text>();
                g.raycastTarget=false;g.font=font;g.supportRichText=false;
                g.verticalOverflow=VerticalWrapMode.Overflow;g.horizontalOverflow=HorizontalWrapMode.Overflow;
                texts.Add(g);
            }
            var label=texts[usedTexts++];
            label.fontSize=Mathf.RoundToInt(size*scale);
            label.alignment=center?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft;
            label.text=s;
            Place(label,x,y,w,h,color);
        }
        void Glyph(float x,float y,Mode m)
        {
            if(m==Mode.Clear || m==Mode.Fair)Dot(x-4,y-3,7,Hex(0xffcf72));
            if(m==Mode.Clear)return;
            if(m==Mode.Fog || m==Mode.Dust)
            {
                for(int i=0;i<3;i++)Box(x-10+(i%2)*4,y-6+i*5,18,2,m==Mode.Fog?bright:Hex(0xffbf73),1);
                return;
            }
            Dot(x-6,y,4.5f,bright);Dot(x,y-3,6.6f,bright);Dot(x+6,y,4.5f,bright);
            Box(x-6,y-1,12,5.5f,bright);
            if(m==Mode.Storm || m==Mode.Rain || m==Mode.Snow)
                for(int i=0;i<3;i++)Dot(x-5+i*5,y+8-i%2*2,1.45f,m==Mode.Storm?Hex(0xffce67):green);
        }
        bool Button(string name,float x,float y,float w,float h,bool on=false)
        {
            Rect r=new Rect(x,y,w,h);
            bool over=r.Contains(mouse);
            Box(x,y,w,h,on?green:over?border:dim,6);
            Text(name,x,y,w,h,w<45?11:name.Length>7&&w<120?12:14,on?ink:bright,true);
            if(clicked && r.Contains(click))
            {
                clicked=false;refresh=-1;return true;
            }
            return false;
        }
        string Circulation(Weather w)=>app.zone!=Climate.Temperate?w.Graded+"  /  "+(w.Wind>=0?"向右":"向左")+System.Math.Abs(w.Wind).ToString("0.0")+" m/s":w.Pattern.LargeText+"  /  "+w.Pattern.MesoText;
        static readonly string[] tabs={"概览","大尺度","中尺度","设置","管理"};
        static readonly string[] tcNames={"默认","低压","风暴","C1","C2","C3","C4","C5","HC"};
        static readonly string[] efNames={"默认","EF1","EF2","EF3","EF4","EF5"};
        static readonly string[] grades={"默认","微弱","中等","较强","强","很强","极端"};
        static readonly string[] quick={"单体雷暴","龙卷风","下击暴流","尘卷风","台风","Hypercane"};
        static readonly int[] localIds={1,10,9,25,7,7};
        float confirmUntil,noticeUntil;
        string notice="";
        void Added(string name){
            confirmUntil=0;notice="已添加  "+name;noticeUntil=Time.unscaledTime+2;
        }
        void ResetButton(float y){
            bool pending=Time.unscaledTime<confirmUntil;
            if(Button(pending?"确认清除手动系统？":"恢复自动演变",18,y,164,32,pending)){
                if(pending){app.Choose(0);confirmUntil=0;noticeUntil=0;}
                else confirmUntil=Time.unscaledTime+3;
            }
            if(Button("天气预报   F9",188,y,164,32,forecast.Visible))forecast.Toggle();
        }
        int Row(string[] names,int selected,float y,int count=0){
            if(count==0)count=names.Length;
            float step=338f/count;
            for(int i=0;i<count;i++)
                if(Button(names[i],18+i*step,y,step-4,30,i==selected))return i;
            return -1;
        }
        void Powers(float y){
            bool tc=o.large==12&&o.mode==0,tw=o.meso==10&&o.mode==0;
            if(o.mode==0&&o.large>0){
                Text(tc?"气旋等级    HC = Hypercane":"大尺度强度",19,y,332,21,13,muted);
                int b=Row(tc?tcNames:grades,o.synopticPower,y+22);
                if(b>=0)app.Power(b,o.localPower,o.funnel);
                y+=57;
            }
            if(o.meso>0||o.mode>0||tc){
                Text(tw?(o.funnel>=6?"等效阵风    陆 / 水龙卷最高 EF2":"等效阵风"):tc?"螺旋雨带强度":o.mode>0?"预设强度":"局地强度",19,y,334,21,13,muted);
                int m=Row(tw?efNames:grades,tw?Math.Max(0,o.localPower-1):o.localPower,y+22,tw&&o.funnel>=6?3:0);
                if(m>=0)app.Power(o.synopticPower,tw&&m>0?m+1:m,o.funnel);
                if(tw){
                    int form=Row(Scale.Shapes,o.funnel,y+54);
                    if(form>=0)app.Power(o.synopticPower,form>=6?Math.Min(3,o.localPower):o.localPower,form);
                }
            }
        }
        void SystemsPage(){
            bool big=page==1;
            var names=big?Pattern.LargeNames:Pattern.MesoNames;
            Text("点击新增一组",18,103,152,27,14,bright);
            Text(Time.unscaledTime<noticeUntil?notice:"可重复添加",173,103,179,27,13,green,true);
            int slot=0;
            for(int i=1;i<names.Length;i++){
                if(!Atmospheres.Option(app.zone,big,i))continue;
                if(Button(names[i],18+113*(slot%3),135+35*(slot/3),108,30,o.mode==0&&i==(big?o.large:o.meso)&&!(big&&i==12&&o.synopticPower==8))){
                    int m=big&&Scale.Supports((Large)i,(Meso)o.meso)?o.meso:big?0:i;
                    if(big)o.synopticPower=0;
                    if(!big||m==0)o.localPower=0;
                    if(m!=10)o.funnel=0;
                    app.Systems(big?i:o.large,m);Added(names[i]);
                }
                slot++;
            }
            if(big&&app.zone==Climate.Temperate&&Button("Hypercane",18,380,108,30,o.mode==0&&o.large==12&&o.synopticPower==8)){
                app.Systems(12,7);app.Power(8,6,0);Added("Hypercane");
            }
            Box(18,449,334,1,border);
            string last=o.mode!=0?"预设  "+labels[o.mode]:o.large==0?"选择上方系统开始添加":
                Pattern.LargeNames[o.large]+(o.meso>0?"  /  "+Pattern.MesoNames[o.meso]:"");
            Text("最近一组    "+last,19,454,334,23,14,green);
            Powers(475);
            ResetButton(622);
        }
        void Home(){
            Box(18,108,334,83,dim,9);
            if(app.inAir&&o.enabled){
                Glyph(41,130,kind);
                Text(reading,61,112,120,33,16,bright);
                Text(wind,192,112,156,33,17,green);
                Text(metrics,28,143,320,21,13,muted);
                Text(Track(),28,165,320,22,13,Hex(0xffc27b));
            }else Text(caption,18,108,334,83,15,muted,true);
            Text("快速添加",19,199,114,26,14,bright);
            Text(Time.unscaledTime<noticeUntil?notice:"强度可在系统页调整",135,199,217,26,13,green,true);
            if(app.zone==Climate.Temperate){
                for(int i=0;i<quick.Length;i++){
                    if(Button(quick[i],18+i%3*113,230+i/3*36,108,31)){
                        app.Systems(i>=4?12:0,localIds[i]);app.Power(i==5?8:0,i==5?6:0,0);Added(quick[i]);
                    }
                }
            }else InsertButtons(232);
            ResetButton(309);
            Text(app.inAir&&o.enabled?Circulation(app.current):caption,19,347,334,25,13,muted);
        }
        void SettingsPage(){
            Text("局部天气预设    F6",19,108,332,26,14,bright);
            int slot=0;
            for(int i=1;i<9;i++){
                if(!Atmospheres.Allow(app.zone,i))continue;
                string name=i==4&&app.zone==Climate.Titan?"甲烷雨":i==5&&app.zone!=Climate.Temperate?"风暴":labels[i];
                if(Button(name,18+slot%4*85,139+slot/4*42,79,36,o.mode==i)){
                    app.Choose(i);confirmUntil=0;
                }
                slot++;
            }
            if(o.mode!=0)Powers(232);
            else Text(o.large>0?"最近添加   "+Pattern.LargeNames[o.large]+(o.meso>0?" / "+Pattern.MesoNames[o.meso]:""):"全球天气自动演变中",19,234,330,36,14,green);
            Box(18,295,334,1,border);
            Text("画质",19,308,44,32,14,bright);
            if(Button(quality,66,308,162,32)){o.quality=(o.quality+1)%4;app.Save();}
            if(Button("气象条",235,308,117,32,o.hud)){o.hud=!o.hud;app.Save();}
            if(Button("风场物理",18,348,108,32,o.forces)){o.forces=!o.forces;app.Save();}
            if(Button("天气声",131,348,108,32,o.sound)){o.sound=!o.sound;app.Save();}
            if(Button("闪电",244,348,108,32,o.flash)){o.flash=!o.flash;app.Save();}
            for(int i=0;i<2;i++){
                float y=390+i*38;
                Text(i==0?strength:sound,19,y,140,31,14,green);
                float value=i==0?o.windStrength:o.volume;
                if(Button("−",157,y,48,31))value-=.1f;
                if(Button("+",211,y,48,31))value+=.1f;
                if(Button("满值",265,y,87,31))value=1;
                value=Mathf.Clamp01(value);
                if(i==0&&value!=o.windStrength){o.windStrength=value;app.Save();}
                if(i==1&&value!=o.volume){o.volume=value;app.Save();}
            }
            if(Button("测风站自动预报",18,468,334,31,o.station)){o.station=!o.station;app.Save();}
            var w=app.current;
            Text(app.failedSave?"设置写入失败":w.Pattern.Meso==Meso.Tornado?w.Pattern.Chain+"  "+w.Pattern.PeakGust.ToString("0")+" m/s":w.Pattern.Large==Large.Typhoon?w.Pattern.LargeText+"   最大持续风 "+w.Pattern.CycloneMax.ToString("0")+" m/s":Circulation(w),19,508,334,24,14,bright);
            Text("能见度  "+RangeText(w.Visibility)+"    地面  "+RangeText(groundRange)+"    "+w.Pressure.ToString("0")+" hPa",19,534,332,22,13,muted);
            Text("云底  "+app.column.CloudBase.ToString("0")+" m    云顶  "+app.column.CloudTop.ToString("0")+" m    "+Scale.WindGrade(w.Wind)+" 级风",19,560,332,22,13,muted);
            Text("附加加速度  "+app.applied.magnitude.ToString("0.00")+" m/s²    垂直风  "+w.Vertical.ToString("+0.0;-0.0;0.0")+" m/s",19,585,332,23,13,muted);
            ResetButton(622);
        }

        internal void Draw()
        {
            usedImages=usedTexts=0;
            Vector2 pos=Input.mousePosition;
            mouse=new Vector2(pos.x,Screen.height-pos.y)/scale-region.position;
            try
            {
                if(!open)
                {
                    Box(0,0,248,region.height,Hex(0x0b1929,.85f),10);
                    Glyph(21,19,kind);
                    Text(reading,41,0,80,38,14,bright);
                    Text(wind,121,0,107,38,14,green);
                    if(region.height>38)Text(Track(),12,32,230,26,12,Hex(0xffc27b));
                    Text("F7",217,0,23,38,12,muted);
                    return;
                }
                {
                    Box(0,4,370,Height,Hex(0x000000,.22f),16);
                    Box(0,0,370,Height,Hex(0x0d1b2b,.98f),16);
                    Text("MultiWeatherEngine",14,6,150,32,14,green);
                    Text("v2.5",162,7,35,31,12,muted);
                    Text("≡",197,7,18,31,15,muted);
                    Text(caption+"   /   starway",16,34,327,21,12,muted);
                    if(Button(o.enabled?"已开启":"已停用",220,9,80,31,o.enabled)){o.enabled=!o.enabled;app.Save();}
                    if(Button("×",313,9,37,31)){Close();return;}
                    for(int j=0;j<tabs.Length;j++)if(Button(tabs[j],18+j*68,63,62,33,page==j)){
                        pending=0;page=j;confirmUntil=0;break;
                    }
                    if(page==0)Home();
                    else if(page==3)SettingsPage();
                    else if(page==4)Manager();
                    else SystemsPage();
                }
            }
            finally
            {
                clicked=false;
                for(int i=usedImages;i<images.Count;i++) images[i].enabled=false;
                for(int i=usedTexts;i<texts.Count;i++) texts[i].enabled=false;
            }
        }
        public void Dispose()
        {
            forecast.Dispose();Close();
            if(canvas)Object.Destroy(canvas.gameObject);
            if(font)Object.Destroy(font);
            if(disc)Object.Destroy(disc);
            if(circle)Object.Destroy(circle);
        }
        public List<int> GetPriority()=>priority;
        public bool PointcastElement(TouchPosition pos)=>open && region.Contains(new Vector2(pos.pixel.x,Screen.height-pos.pixel.y)/scale);
        public void OnInputStart(OnInputStartData data){}
        public void OnInputStay(OnInputStayData data){}
        public void OnInputEnd(OnInputEndData data)
        {
            if(!data.LeftClick || !open || dragging || headerPress)return;
            click=new Vector2(data.position.pixel.x,Screen.height-data.position.pixel.y)/scale-region.position;
            clicked=true;refresh=-1;
        }
        public void OnTouchLongClick(OnTouchLongClickData data){}
        public void OnNotStationary(OnNotStationary data){}
        public void OnDrag(DragData data){}
        public void OnZoom(ZoomData data){}
        public void OnMouseEnter(){}
        public void OnMouseExit(){}
    }
}







