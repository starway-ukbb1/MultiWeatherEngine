using System;
using System.Collections.Generic;
using UnityEngine;
namespace MultiWeatherEngine {
    public sealed partial class WeatherController {
        internal double panelLongitude;
        internal void EditBody(int id,int grade){
            var body=choice.World.Find(id);
            if(body.Id==0)return;
            choice.World=choice.World.Edit(id,grade,field.Time);
            if(body.Group!=0&&body.Group==group){
                if(grade==0){
                    if(body.Big){settings.large=0;settings.synopticPower=choice.LargeLevel=0;}
                    settings.meso=0;
                }else if(body.Big)settings.synopticPower=choice.LargeLevel=grade;
                else settings.localPower=choice.LocalLevel=grade;
                Save();
            }
            field.Choice=choice;revision++;field.Key=unchecked(settings.Key+revision*100000007);
            lastSample=-100;Record();
        }
    }
    internal sealed partial class Panel {
        bool dragging,placed,headerPress;
        Vector2 anchor,grab;
        void DragHeader(Vector2 point,bool down,bool held){
            if(down){
                grab=point-region.position;
                headerPress=dragging=new Rect(0,0,215,55).Contains(grab);
            }
            if(!held)dragging=false;
            if(!dragging)return;
            anchor=point-grab;placed=true;clicked=false;
        }
        const int Rows=7;
        readonly int[] previousRows=new int[Rows];
        readonly List<Body> matches=new List<Body>();
        static readonly string[] filters={"全部","大尺度","中尺度","自然","手动"};
        int selected,tracked,pending,filter,index;
        float expires;
        SurfaceGrid scope;
        void ResetManager(){
            selected=tracked=pending=filter=index=0;
            Array.Clear(previousRows,0,Rows);
        }
        static string NameOf(Body b)=>b.Big?Pattern.LargeNames[(int)b.Broad]:Pattern.MesoNames[(int)b.Local];
        static string LevelOf(Body b)=>b.Broad==Large.Typhoon?tcNames[b.Grade]:b.Local==Meso.Tornado?efNames[Math.Max(1,Math.Min(b.Shape>=6?2:5,b.Grade-1))]:grades[b.Grade];
        string Direction(Body b){
            float d=app.choice.World.Offset(b,app.field.Time,app.panelLongitude);
            return Math.Abs(d)<1?"中心":(d>0?"← ":"→ ")+RangeText(Math.Abs(d));
        }
        void Manager(){
            var w=app.choice.World;
            if(w==null){Text("当前天体无天气系统",18,140,334,30,15,muted,true);return;}
            int f=Row(filters,filter,108);
            if(f>=0){filter=f;index=selected=pending=0;}
            matches.Clear();
            for(int i=w.Items.Length-1;i>=0;i--){
                var b=w.Items[i];
                if(filter==1&&!b.Big||filter==2&&b.Big||filter==3&&b.Group!=0||filter==4&&b.Group==0)continue;
                matches.Add(b);
            }
            int pages=Math.Max(1,(matches.Count+Rows-1)/Rows);
            index=Math.Min(index,pages-1);
            Text("全球 "+w.Items.Length+"   /   筛选 "+matches.Count,19,143,170,26,13,muted);
            Text("等级",191,143,50,26,12,muted,true);
            Text("距视点",252,143,93,26,12,muted,true);
            for(int i=0;i<Rows;i++){
                int n=index*Rows+i;
                int shown=previousRows[i];previousRows[i]=0;
                if(n>=matches.Count)continue;
                var b=matches[n];previousRows[i]=b.Id;
                float y=172+i*35;
                bool on=selected==b.Id;
                if(Button("",18,y,334,31,on)&&shown!=0){
                    selected=shown;pending=0;
                }
                var c=on?ink:bright;
                Text("#"+b.Id,25,y,70,31,12,on?ink:tracked==b.Id?green:muted);
                Text(NameOf(b),93,y,100,31,13,c);
                Text(LevelOf(b),191,y,50,31,13,c,true);
                Text(Direction(b),248,y,99,31,13,c,true);
            }
            if(matches.Count==0)Text("没有符合条件的系统",18,258,334,36,14,muted,true);
            if(Button("上一页",18,422,90,30)&&index>0){index--;pending=0;}
            Text((index+1)+" / "+pages,110,422,150,30,14,bright,true);
            if(Button("下一页",262,422,90,30)&&index+1<pages){index++;pending=0;}
            Box(18,465,334,1,border);
            var s=w.Find(selected);
            if(s.Id==0){
                Text(selected==0?"点选系统以调整强度、定位或删除":"该系统已消散或合并，请重新选择",18,495,334,32,14,muted,true);
                if(tracked!=0&&Button("取消定位  #"+tracked,18,594,334,35,true))tracked=0;
                return;
            }
            double dt=app.field.Time-w.Time;
            double deg=Math.IEEERemainder(s.Project(dt,out _)/w.Radius*180/Math.PI,360);
            string state=s.AbsorbedBy!=0?"并入 #"+s.AbsorbedBy:s.Pair!=null?"互旋中":s.Big?"大尺度":s.Parent==0?"失去母体":"母体 #"+s.Parent;
            Text("#"+s.Id+"  "+NameOf(s)+"   ·   "+(s.Group==0?"自然":"手动")+"   ·   "+state,19,471,334,27,14,green);
            float speed=s.Track((float)dt);
            Text("中心 "+Direction(s)+"    极角 "+deg.ToString("0.00")+"°    "+(speed>0?"← ":"→ ")+Math.Abs(speed).ToString("0.0")+" m/s",19,499,334,25,13,bright);
            bool tw=s.Local==Meso.Tornado,tc=s.Broad==Large.Typhoon;
            var names=tw?efNames:tc?tcNames:grades;
            int count=tw&&s.Shape>=6?2:names.Length-1;
            float step=338f/count;
            for(int i=1;i<=count;i++){
                int grade=tw?i+1:i;
                if(Button(names[i],18+(i-1)*step,535,step-4,32,names[i]==LevelOf(s))){
                    app.EditBody(selected,grade);pending=0;
                }
            }
            if(Time.unscaledTime>expires)pending=0;
            if(Button(tracked==selected?"取消定位":"定位到 HUD",18,582,161,34,tracked==selected)){
                tracked=tracked==selected?0:selected;pending=0;
                if(tracked!=0&&!o.hud){o.hud=true;app.Save();}
            }
            if(Button(pending==selected?"确认删除 #"+selected:"删除此系统",187,582,165,34)){
                if(pending==selected){
                    app.EditBody(selected,0);
                    if(tracked==selected)tracked=0;
                    selected=pending=0;return;
                }
                pending=selected;expires=Time.unscaledTime+4;
            }
            Text(pending!=0?(s.Big?"删除后附属系统将失去支持，等待重新挂载或消散":"再次点击确认，4 秒后自动取消"):tracked==0?"定位后收起面板，可在飞行 HUD 追踪中心":"正在定位 #"+tracked+"   ·   收起面板查看方向和距离",18,621,334,32,13,pending!=0?Hex(0xffbc75):muted,true);
        }
    }
}
