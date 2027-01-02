using UnityEngine;
using UnityEngine.UI;
using SFS.World;
using TMPro;
using Object=UnityEngine.Object;

namespace MultiWeatherEngine
{
    internal sealed class DownPointer : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh){
            mesh.Clear();
            mesh.AddVert(Vector3.zero,color,Vector2.zero);
            mesh.AddVert(new Vector3(24,0),color,Vector2.zero);
            mesh.AddVert(new Vector3(12,-15),color,Vector2.zero);
            mesh.AddTriangle(0,1,2);
        }
    }
    // Flight has no editor StatsMenu instance. Match its geometry in screen
    // space using the live SFS text template and a non-interactive canvas.
    sealed class ForecastPopup
    {
        readonly WeatherController app;
        RectTransform root,card,arrow,bar,track,lower,details,frame,shadow;
        TextMeshProUGUI title;
        readonly TextMeshProUGUI[] labels=new TextMeshProUGUI[9],values=new TextMeshProUGUI[9];
        static readonly string[] captions={"天气","风速","气温 / 气压","能见度","1 分钟后","3 分钟后","5 分钟后","预警","云量"};
        bool owned,manual,dismissed,station;
        float refresh;
        Sprite round;
        // Editor stats width 315, title 30, rows 25 + 8 at 0.675 screen scale.
        const float W=213, H=152, Line=22.275f;
        bool expanded;
        float Height=>expanded?H+6*Line+13:H;
        internal void Details(){
            if(!owned){manual=true;dismissed=false;expanded=true;return;}
            expanded=!expanded;Layout();refresh=-1;
        }
        internal ForecastPopup(WeatherController app){this.app=app;}
        internal bool Visible=>owned&&root&&root.gameObject.activeInHierarchy;
        internal bool OnLeft=>Visible&&card.position.x+W*.5f*card.lossyScale.x<Screen.width*.5f;
        internal void Toggle(){
            if(owned||manual){dismissed=app.station.near;manual=false;Release();return;}
            manual=true;dismissed=false;
        }
        void Release(){
            if(owned&&root)root.gameObject.SetActive(false);
            owned=false;expanded=false;
        }
        internal void Reset(){Release();manual=dismissed=false;}
        internal void Dispose(){Reset();if(root)Object.Destroy(root.gameObject);}
        static void Place(RectTransform r,float x,float y,float width,float height){
            r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);
            r.localScale=Vector3.one;r.localRotation=Quaternion.identity;
            r.sizeDelta=new Vector2(width,height);r.anchoredPosition=new Vector2(x,-y);
        }
        RectTransform Box(string name,float x,float y,float width,float height,int rgb,float radius=0,float alpha=1){
            var r=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(card,false);Place(r,x,y,width,height);
            var image=r.gameObject.AddComponent<Image>();
            image.raycastTarget=false;
            image.color=new Color((rgb>>16)/255f,((rgb>>8)&255)/255f,(rgb&255)/255f,alpha);
            if(radius>0){image.sprite=round;image.type=Image.Type.Sliced;image.pixelsPerUnitMultiplier=15/radius;}
            return r;
        }
        TextMeshProUGUI Text(TextMeshProUGUI source,float x,float y,float width,float height,float size,TextAlignmentOptions align){
            var label=Object.Instantiate(source,card,false);
            label.gameObject.SetActive(true);
            var fit=label.GetComponent<ContentSizeFitter>();if(fit)fit.enabled=false;
            Place(label.rectTransform,x,y,width,height);
            label.color=Color.white;label.fontStyle=FontStyles.Normal;label.margin=Vector4.zero;label.raycastTarget=false;
            label.alignment=align;label.enableAutoSizing=true;label.fontSizeMin=11;label.fontSizeMax=size;
            label.textWrappingMode=TextWrappingModes.NoWrap;label.overflowMode=TextOverflowModes.Ellipsis;
            label.text="";
            return label;
        }
        void Build(GameSelector selector){
            root=new GameObject("MultiWeatherEngine Forecast",typeof(RectTransform),typeof(Canvas)).GetComponent<RectTransform>();
            root.SetParent(app.transform,false);
            var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=30990;
            card=new GameObject("Station stats",typeof(RectTransform)).GetComponent<RectTransform>();
            card.SetParent(root,false);Place(card,0,0,W,H);
            shadow=Box("Shadow",-2,0,W+4,H+3,0x162841,11,.19f);
            frame=Box("Frame",0,0,W,H,0xbed1eb,10,100/255f);
            Box("Title",1,0,W-2,32,0x162337,10,.9f);
            Box("Observation",4,43,W-8,49,0,6,64/255f);
            details=Box("Details",4,99,W-8,6*Line+6,0,6,64/255f);
            lower=Box("Summary",4,99,W-8,49,0,6,.40f);
            track=Box("Track",10,126,W-20,18,0x233951,0,.52f);
            bar=Box("Fill",10,126,W-20,18,0xffffff);
            arrow=new GameObject("Down",typeof(RectTransform)).GetComponent<RectTransform>();
            arrow.SetParent(card,false);Place(arrow,0,H,24,15);
            var triangle=arrow.gameObject.AddComponent<DownPointer>();
            triangle.color=new Color32(87,116,157,204);triangle.raycastTarget=false;
            var font=selector.navigateButton.transform.Find("Text").GetComponent<TextMeshProUGUI>();
            title=Text(font,4,0,W-8,32,20.25f,TextAlignmentOptions.Center);
            title.fontStyle=FontStyles.Bold;
            for(int i=0;i<9;i++){
                float y=i<2?46+i*Line:102+(i-2)*Line;
                float split=i==2?87:i==3?86:i<2?68:76;
                labels[i]=Text(font,10,y,split-10,Line,16.31f,TextAlignmentOptions.Left);
                labels[i].text=captions[i];
                values[i]=Text(font,split,y,W-split-10,Line,16.31f,TextAlignmentOptions.Right);
            }
        }
        void Layout(){
            float h=Height;
            card.sizeDelta=frame.sizeDelta=new Vector2(W,h);
            shadow.sizeDelta=new Vector2(W+4,h+3);
            details.gameObject.SetActive(expanded);
            for(int i=2;i<8;i++){
                labels[i].gameObject.SetActive(expanded);
                values[i].gameObject.SetActive(expanded);
            }
            lower.anchoredPosition=new Vector2(4,53-h);
            track.anchoredPosition=bar.anchoredPosition=new Vector2(10,26-h);
            labels[8].rectTransform.anchoredPosition=new Vector2(10,51-h);
            values[8].rectTransform.anchoredPosition=new Vector2(76,51-h);
        }
        internal void Update(bool active,Sprite sprite){
            if(!active||!app.settings.enabled||!app.inAir||WorldView.main.scaledSpace.Value){Reset();return;}
            bool near=app.station.near;
            if(!near)dismissed=false;
            if(owned&&station!=near){Release();manual=false;}
            var selector=GameSelector.main;
            if(!selector||selector.menuHolder.gameObject.activeInHierarchy||(!manual&&(!near||dismissed))){Release();return;}
            if(!root){round=sprite;Build(selector);owned=false;}
            if(!owned){
                station=near;refresh=-1;
                root.gameObject.SetActive(true);
                title.text=station?"测风站预报":"天气预报";
                labels[1].text=station?"10 米风":"风速";
                labels[3].text=station?"24h 雨 / 雪":"能见度";
                Layout();owned=true;
            }
            if(Time.unscaledTime>=refresh)Sample();
            Position();
        }
        void Position(){
            var view=WorldView.main;
            var camera=view.worldCamera.camera;
            float zoom=Mathf.Max(1,view.viewDistance.Value);
            float scale=Mathf.Min(1,Mathf.Min(Screen.height/1080f,Screen.width/1920f));
            scale*=Mathf.Min(1,280/zoom);
            var player=PlayerController.main?PlayerController.main.player.Value:null;
            Vector2 ship=new Vector2(.5f*Screen.width,.5f*Screen.height);
            float extent=6;
            if(player&&player.location&&player.location.planet.Value==app.planet){
                var local=WorldView.ToLocalPosition(player.location.position.Value);
                ship=camera.WorldToScreenPoint(local);
                float radius=player is Rocket rocket&&rocket.rb2d&&rocket.partHolder.parts.Count>0?rocket.GetSizeRadius():2;
                extent=Mathf.Max(6,Mathf.Abs(camera.WorldToScreenPoint((Vector3)local+camera.transform.up*radius).y-ship.y));
            }
            Vector2 point=ship+Vector2.up*extent;
            // Point at the radar dome, not at the clearance height of the mast.
            if(station)point=app.station.Project(camera,-5.6f,21.5f+5.48f);
            float topMargin=Screen.height-65;
            float gap=station?2*scale:5;
            float bottom=point.y+gap+15*scale;
            float center=point.x;
            if(station){
                // Keep the cups visible by sliding the card sideways while the tip stays put.
                var mast=app.station.Project(camera,16,40.22f);
                var edge=app.station.Project(camera,14,40.22f);
                float side=Mathf.Sign(mast.x-point.x);
                float shift=Mathf.Clamp(W*.5f*scale+4*scale-Mathf.Abs(edge.x-point.x),0,(W*.5f-17)*scale);
                center-=side*shift*Mathf.Clamp01((mast.y+3*scale-bottom)/(5*scale));
            }
            if(Mathf.Abs(ship.x-center)<W*scale*.5f+extent&&ship.y-extent<bottom+Height*scale)
                bottom=Mathf.Max(bottom,ship.y+extent+gap+15*scale);
            float available=topMargin-bottom;
            if(available<Height*scale&&available>Height*scale*.55f)scale=available/Height;
            float width=W*scale;
            float x=Mathf.Clamp(center-width*.5f,8,Screen.width-width-8);
            float top=Mathf.Clamp(bottom+Height*scale,Height*scale+22,topMargin);
            if(top-Height*scale<ship.y+extent&&top>ship.y-extent&&x<ship.x+extent&&x+width>ship.x-extent)
                x=ship.x>Screen.width*.5f?Mathf.Max(8,ship.x-extent-width-8):Mathf.Min(Screen.width-width-8,ship.x+extent+8);
            card.localScale=Vector3.one*scale;
            card.anchoredPosition=new Vector2(x,top-Screen.height);
            arrow.anchoredPosition=new Vector2(Mathf.Clamp((point.x-x)/scale-12,5,W-29),-Height);
        }
        static string Wind(Weather w)=>(w.Wind<0?"← ":"→ ")+Mathf.Abs(w.Wind).ToString("0.0")+" m/s";
        void Sample(){
            refresh=Time.unscaledTime+.35f;
            var w=station?app.station.reading:app.current;
            values[0].text=w.Pattern.Large==Large.Typhoon&&w.Pattern.Grade==8?"Hypercane":w.Graded;
            values[1].text=Wind(w);
            values[2].text=w.Temperature.ToString("0")+" °C   "+w.Pressure.ToString("0")+" hPa";
            values[3].text=station?app.station.dailyRain.ToString("0.0")+" / "+app.station.dailySnow.ToString("0.0")+" mm":w.Visibility<1000?w.Visibility.ToString("0")+" m":(w.Visibility*.001f).ToString("0.0")+" km";
            string warning=w.Hazard;
            for(int i=0;i<3;i++){
                var p=station?app.station.outlook[i]:app.Predict(60+120*i);
                values[4+i].text=p.Label+"  "+Wind(p);
                if(warning==""&&p.Hazard!="")warning=(1+2*i)+" 分钟后 "+p.Hazard;
            }
            values[7].text=warning==""?"暂无预警":warning;
            float cover=station?w.Cover:app.column.Cover;
            labels[8].text=expanded?"云量":warning!=""?"预警":"1 分钟后";
            values[8].text=expanded?Mathf.RoundToInt(100*cover)+"%":warning!=""?warning:values[4].text;
            bar.sizeDelta=new Vector2((W-20)*Mathf.Clamp01(cover),18);
        }
    }
}


