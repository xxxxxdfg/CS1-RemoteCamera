using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using ColossalFramework;
using HarmonyLib;
using UnityEngine;
using CS1RemoteCamera;
using ICities;
using ColossalFramework.Globalization;
using Patch=CS1RemoteCamera.Patch;

class Check {
    sealed class SettingsMenu : UIHelperBase
    {
        internal OnCheckChanged fast;
        internal OnValueChanged slider;
        internal bool initial;
        public UIHelperBase AddGroup(string name){return this;}
        public object AddButton(string name,OnButtonClicked b){return null;}
        public object AddSpace(int n){return null;}
        public object AddCheckbox(string name,bool v,OnCheckChanged b)
        {
            if(name.Contains("1.5")) { initial=v; fast=b; }
            return null;
        }
        public object AddSlider(string name,float min,float max,float step,float value,OnValueChanged b){slider=b;return null;}
        public object AddDropdown(string name,string[] items,int n,OnDropdownSelectionChanged b){return null;}
        public object AddTextfield(string name,string def,OnTextChanged b,OnTextSubmitted s){throw new NotSupportedException();}
    }
    static SettingsMenu Menu(string language)
    {
        var lm=FormatterServices.GetUninitializedObject(typeof(LocaleManager));
        typeof(LocaleManager).BaseType.GetField("sInstance",BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public).SetValue(null,lm);
        typeof(LocaleManager).GetField("m_CurrentCode",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(lm,language);
        var menu=new SettingsMenu();
        new CS1RemoteCamera.Mod().OnSettingsUI(menu);
        Require(menu.fast!=null && menu.slider!=null,"settings controls");
        return menu;
    }
    static void Require(bool ok,string name){ if(!ok) throw new Exception(name); }
    static bool Close(float a,float b){return Math.Abs(a-b)<.0001f;}
    static int observed;
    static int fpsObserved;
    static IEnumerable<CodeInstruction> InspectFps(IEnumerable<CodeInstruction> il)
    {
        string prev="";
        int x=0,y=0,scroll=0,reset=0,show=0;
        foreach(var ins in il)
        {
            var m=ins.operand as MethodInfo;
            if(m!=null && m.DeclaringType==typeof(FpsInput))
            {
                if(m.Name=="Horizontal" && prev=="get_MouseMoveHori") x++;
                if(m.Name=="Vertical" && prev=="get_MouseMoveVert") y++;
            }
            prev=m==null?"":m.Name;
            if(prev=="get_MouseScroll") scroll++;
            if(prev=="InputReset") reset++;
            if(prev=="ShowCursor") show++;
            yield return ins;
        }
        Require(x==1 && y==1 && scroll==1 && reset==1 && show==1,"FPS2 IL");
        fpsObserved++;
    }
    static MethodInfo TestFps()
    {
        var a=Assembly.Load("FPSCamera");
        var input=AccessTools.Method(a.GetType("FPSCamera.Controller",true),"_GetInputOffsetAfterHandleInput");
        FpsPatch.Install(a); FpsPatch.Install(a);
        var spy=new Harmony("test.cs1.fps");
        var check=new HarmonyMethod(typeof(Check),"InspectFps");
        check.priority=Priority.Last;
        spy.Patch(input,transpiler:check);
        Require(fpsObserved==1,"checked real FPS2 handler");
        spy.UnpatchAll("test.cs1.fps");
        bool rejected=false;
        try{FpsPatch.Rewrite(new[]{new CodeInstruction(OpCodes.Ret)});}
        catch(InvalidOperationException){rejected=true;}
        Require(rejected,"unrecognized FPS2 IL");
        CameraInput.Mode=2;
        Require(Close(FpsInput.Horizontal(-2),-2) && Close(FpsInput.Vertical(3),3),"native mode");
        CameraInput.Mode=0;
        CameraInput.Active=true;
        Require(!FpsInput.BeforeCursor(false) && !CameraInput.Active,"FPS2 takes hidden cursor from middle drag");
        Require(FpsInput.BeforeCursor(true) && !FpsInput.BeforeCursor(false),"Ctrl shows then hides cursor");
        var area=new GameArea{handle=new IntPtr(1),width=800,height=600};
        var f=new FpsMotion();
        int checks=0;
        Func<bool> host=delegate {checks++;return true;};
        var ordinary=new CS1RemoteCamera.Motion();
        int[] steps={-120,-33,-1,0,1,33,120};
        int pairs=0;
        var menu=Menu("zh-CN");
        Require(!menu.initial && !CameraInput.FastRotation && CameraInput.Gain==1f,"classic by default");
        foreach(bool fast in new[]{false,true})
        foreach(float gain in new float[]{.25f,1f,3f})
        foreach(int dx in steps)
        foreach(int dy in steps)
        {
            menu.fast(fast);
            menu.slider(gain);
            float scale=fast?.1f:.025f;
            ordinary.Move(400,-300,true,0,CameraInput.Gain,true);
            ordinary.Move(400+dx,-300+dy,true,1,CameraInput.Gain,false);
            f.End();
            f.Sample(area,400,-300,0,0,true,false,host,CameraInput.Gain);
            f.Sample(area,400+dx,-300+dy,1,.02f,true,false,host,CameraInput.Gain);
            Require(Close(ordinary.dx,dx*scale*gain) && Close(ordinary.dy,dy*scale*gain)
                && Close(f.Drag.dx,ordinary.dx) && Close(f.Drag.dy,ordinary.dy),"both speed profiles");
            pairs++;
        }
        f.End();
        var reopened=Menu("en");
        Require(reopened.initial,"fast setting survives menu reopen");
        reopened.fast(false); reopened.slider(1);
        Require(!CameraInput.FastRotation && CameraInput.Gain==1f,"switch back to classic");
        Console.WriteLine("PASS "+pairs+" signed XY samples, classic and fast, both cameras, menu callbacks, hidden cursor and Ctrl handoff");
        for(int i=0;i<=240;i++)
        {
            int x=i==0?400:420+((i-1)%10)*20;
            Require(f.Sample(area,x,-300,i,i*.025f,true,false,host,1),"RDP no middle");
            Require(Close(f.Drag.dx,i==0?0:.5f) && Close(f.Drag.dy,0),"FPS2 sustained movement");
            if(x==600)
            {
                Require(f.Drag.NeedsCenter(600,300,800,600,i*.025f),"FPS2 recenter");
                f.Drag.Centered(400,-300,i*.025f);
            }
        }
        Require(f.Sample(area,420,-290,250,7,true,false,host,1) && f.Drag.dx==0 && f.Drag.dy==0,"Ctrl or arrow key gap");
        Require(f.Sample(area,400,-310,251,7.02f,true,false,host,2) && Close(f.Drag.dx,-1) && Close(f.Drag.dy,-1),"signed vertical and gain");
        area.width=810;
        Require(f.Sample(area,300,-230,252,7.04f,true,false,host,1) && f.Drag.dx==0 && f.Drag.dy==0,"resize");
        Require(!f.Sample(area,-10,-230,253,7.06f,true,false,host,1) && !f.Using,"outside window");
        Require(checks==0,"no RDP host lookup");
        for(int i=0;i<12;i++)
            Require(!f.Sample(area,200+i*6,-300,i,1,false,true,host,1),"native priority");
        for(int i=0;i<5;i++)
            Require(f.Sample(area,200+i*6,-300,i,1,false,false,host,1)==(i>=3),"Sunshine activation");
        Require(checks==1 && Close(f.Drag.dx,.15f),"stream delta");
        f.End();
        Require(!f.Using && f.Drag.dx==0,"reset on exit");
        Console.WriteLine("PASS FPS2 "+a.GetName().Version+" axis hooks, cursor, reset, scroll, RDP, Ctrl gap, gain, resize and Sunshine");
        return input;
    }
    static IEnumerable<CodeInstruction> Inspect(IEnumerable<CodeInstruction> il)
    {
        int axis=0,key=0,threshold=0,edge=0,analog=0;
        foreach(var x in il) {
            MethodInfo m=x.operand as MethodInfo;
            if(m!=null && m.DeclaringType==typeof(CameraInput)) {
                if(m.Name=="Axis")axis++;
                if(m.Name=="Pressed")key++;
                if(m.Name=="LockThreshold")threshold++;
                if(m.Name=="EdgePosition")edge++;
            } else if(m!=null && m.DeclaringType==typeof(Input) && m.Name=="GetAxis")analog++;
            yield return x;
        }
        Require(axis==4 && key==1 && threshold==1 && edge==1 && analog==2,"camera IL");
        observed++;
    }
    static void TestStreaming(GameArea area){
        Require(StreamProbe.Matches(2,2,"Sunshine.EXE") && !StreamProbe.Matches(1,2,"sunshine.exe") &&
            !StreamProbe.Matches(1,1,"sunshinesvc.exe") && !StreamProbe.Matches(0,0,"sunshine.exe"),"host identity and session");
        var probe=new StreamProbe();
        int checks=0;
        Func<bool> host=delegate { checks++;return true; };
        for(int i=0;i<50;i++)
            Require(!probe.Observe(area,-1600+i*10,224,i,i==2,host),"native movement keeps control");
        probe.End();
        for(int i=0;i<12;i++)
            Require(!probe.Observe(area,-1600+i%5,224,i,false,host),"small jitter");
        probe.End();
        Require(!probe.Observe(area,-1600,224,0,false,host) &&
            !probe.Observe(area,-1580,224,1,false,host) && !probe.Observe(area,-1560,224,2,false,host) &&
            !probe.Observe(area,-1540,224,4,false,host),"no detection across missed frames");
        probe.End();
        var other=area; other.left+=40;
        for(int i=0;i<10;i++)
            Require(!probe.Observe(i==2?other:area,-1600+i*10,224,i,false,host),"moved window");
        Require(checks==0,"normal input must not query WTS");
        probe.End();
        for(int i=0;i<12;i++)
            Require(!probe.Observe(area,-1600+i*10,224,i,false,delegate {checks++; return false;}),"no Sunshine");
        Require(checks==1,"one failed host query per drag");
        probe.End();
        for(int i=0;i<4;i++)
            Require(probe.Observe(area,-1600,224+i*4,i,false,host)==(i==3),"minimum vertical trigger");
        Require(checks==2 && probe.Using,"fallback latched once");
        var start=new CursorOrigin();
        probe.SavePress(start);
        int x,y;
        start.Hold(area,-1600,236,3);
        Require(start.Release(area,-960,440,4,out x,out y) && x==-1600 && y==224,"original pre-probe click");
        probe.Continue(4);
        Require(!probe.Expired(5)&&probe.Expired(6),"streaming guard");
        probe.End();
        Require(!probe.Using&&!probe.Watching,"release resets streaming");
        Console.WriteLine("PASS Sunshine session, service exclusion, native priority, jitter, gaps, window change, missing axes and initial position");
        Console.WriteLine("Sunshine in offline session: "+Windows.SunshineInSession());
    }
    static void Test(){
        Console.WriteLine("Full mode: "+(typeof(NetSegment).GetField("m_startNode").FieldType==typeof(uint)));
        var method=AccessTools.Method(typeof(CameraController),"HandleMouseEvents",new[]{typeof(float)});
        Patch.Install();Patch.Install();
        var info=Harmony.GetPatchInfo(method);
        Require(info.Transpilers.Count==1 && info.Transpilers[0].owner==Patch.Owner,"owner");
        var spy=new Harmony("test.cs1.check");
        var check=new HarmonyMethod(typeof(Check),"Inspect");
        check.priority=Priority.Last;
        spy.Patch(method,transpiler:check);
        Require(observed==1,"instrumentation");
        spy.UnpatchAll("test.cs1.check");
        Console.WriteLine("Harmony installed, checked 7 call sites, 2 analog axes untouched");
        bool blocked=false;
        try{Patch.Rewrite(new CodeInstruction[]{new CodeInstruction(OpCodes.Ret)});}
        catch(InvalidOperationException){blocked=true;}
        Require(blocked,"unknown IL");
        var d=CameraInput.Drag;
        d.Move(500,400,true,1,1,false);
        Require(d.dx==0 && d.dy==0,"starts zero");
        d.Move(540,380,true,2,1,false);
        Require(Close(d.dx,1)&&Close(d.dy,-.5f),"signed movement");
        var v=new Vector2(3,4);
        CameraInput.Active=true;
        Require(CameraInput.LockThreshold(ref v)==0 && Close(CameraInput.Axis("Mouse X"),1) && Close(CameraInput.Axis("Mouse Y"),-.5f),"remote camera");
        CameraInput.Active=false;
        Require(Close(CameraInput.LockThreshold(ref v),5),"native threshold");
        d.Move(580,380,true,3,2,false);
        Require(Close(d.dx,2),"gain");
        d.Move(2000,500,true,4,1,false);
        Require(d.dx==0&&d.dy==0,"warp");
        d.Move(2030,500,true,8,1,false);Require(d.dx==0,"frame gap");
        d.Move(2050,560,false,9,1,false);Require(d.dx==0&&d.dy==0,"change source");
        d.Move(2060,570,false,10,1,true);Require(d.dx==0&&d.dy==0,"restart drag");
        d.End(); d.Move(2200,650,false,11,1,false);Require(d.dx==0&&d.dy==0,"new drag");
        Require(!CameraInput.Select(0,false)&&CameraInput.Select(0,true)&&CameraInput.Select(1,false)&&!CameraInput.Select(2,true),"mode");
        Console.WriteLine("Motion signed X/Y, gain, release, recenter, focus gap, local/RDP/manual modes OK");
        d.End();
        d.Move(-1536,-600,true,1,1,true,1);
        Require(d.NeedsCenter(384,600,1920,1080,1),"first press");
        Require(!d.NeedsCenter(1920,600,1920,1080,1) && !d.NeedsCenter(-1,0,1920,1080,1),"outside window");
        d.Centered(-960,-540,1);
        d.Move(-960,-540,true,2,1,false,1.02f);
        Require(d.dx==0 && d.dy==0,"center must not rotate");
        d.Move(-1528,-608,true,3,1,false,1.04f);
        Require(Close(d.dx,.2f)&&Close(d.dy,-.2f),"delayed pre-warp packet");
        Require(!d.NeedsCenter(392,608,1920,1080,1.04f),"no rapid retries");
        d.Move(-960,-540,true,4,1,false,1.06f);
        Require(d.dx==0 && d.dy==0,"late acknowledgement");
        d.Move(-920,-550,true,5,1,false,1.08f);
        Require(Close(d.dx,1)&&Close(d.dy,-.25f),"post-center movement");
        d.End();
        Require(!d.NeedsCenter(14,12,1920,1080,2),"released");
        d.Move(400,-300,true,0,1,true,2);
        Require(!d.NeedsCenter(400,300,800,600,2),"already centered");
        int cx=400,cy=-300,warps=0;
        float total=0;
        for(int tick=1;tick<=240;tick++){
            float t=2+.025f*tick;
            cx+=20;
            d.Move(cx,cy,true,tick,1,false,t);
            total+=d.dx;
            Require(Close(d.dx,.5f) && d.dy==0,"continuous rotation");
            if(d.NeedsCenter(cx,-cy,800,600,t)){
                cx=400;d.Centered(cx,cy,t);warps++;
            }
        }
        Require(warps==24 && Close(total,120),"rotation sum");
        d.Move(400,-100,true,241,1,false,8.2f);
        Require(d.NeedsCenter(400,100,800,600,8.2f),"vertical threshold");
        d.Move(400,-100,false,242,1,false,8.5f);
        Require(!d.NeedsCenter(400,100,800,600,8.5f),"no Windows positioning in fallback mode");
        Console.WriteLine("PASS 24 consecutive warps, no drift, delayed RDP samples, negative monitor coordinates, vertical threshold and release");
        var point=new CursorOrigin();
        var area=new GameArea{handle=new IntPtr(42),left=-1920,top=-100,width=1920,height=1080};
        TestStreaming(area);
        int rx,ry;
        point.Hold(area,-1600,224,1);
        for(int i=2;i<=241;i++)point.Hold(area,-960+20*(i%10),440,i);
        Require(point.Release(area,-950,430,242,out rx,out ry) && rx==-1600 && ry==224,"initial point retained");
        Require(!point.Release(area,-950,430,243,out rx,out ry),"return only once");
        point.Hold(area,-960,440,250);
        Require(point.Release(area,-935,412,251,out rx,out ry) && rx==-960 && ry==440,"pressed exactly at center");
        point.Hold(area,-1200,-65,255);
        Require(point.Release(area,-800,390,256,out rx,out ry) && rx==-1200 && ry==-65,"screen Y and new gesture");
        var changed=area; changed.width=1800;
        point.Hold(area,-1200,123,260);
        Require(!point.Release(changed,-950,430,261,out rx,out ry),"window resized");
        changed=area; changed.handle=new IntPtr(43);
        point.Hold(area,-1200,123,270);
        point.Hold(changed,-900,380,271);
        Require(!point.Release(area,-950,430,272,out rx,out ry),"window changed");
        point.Hold(area,-1200,123,280);
        Require(!point.Release(area,10,30,281,out rx,out ry),"released outside client area");
        point.Hold(area,-1200,123,290);
        Require(point.Expired(292) && !point.Release(area,-950,430,292,out rx,out ry),"frame gap");
        point.Hold(area,-1200,123,300);point.Cancel();
        Require(!point.Release(area,-950,430,301,out rx,out ry),"focus loss or modal");
        bool ours=false;
        Require(!CameraInput.NextVisible(true,true,ref ours)&&ours,"hide visible pointer");
        Require(!CameraInput.NextVisible(true,false,ref ours)&&ours,"remain hidden during drag");
        Require(CameraInput.NextVisible(false,false,ref ours)&&!ours,"restore visibility");
        Require(!CameraInput.NextVisible(true,false,ref ours)&&!ours&&!CameraInput.NextVisible(false,false,ref ours),"respect other owner");
        Console.WriteLine("PASS hidden drag, restore once, preserve pre-hidden pointer, screen coordinates, focus, modal, resize and outside release");
        Console.WriteLine("WTS probe in offline test session: "+Windows.Rdp());
        var fps=TestFps();
        Patch.Remove();
        var fpsInfo=Harmony.GetPatchInfo(fps);
        Require(fpsInfo==null||fpsInfo.Transpilers.Count==0,"FPS2 unpatch");
        info=Harmony.GetPatchInfo(method);
        Require(info==null||info.Transpilers.Count==0,"unpatch");
        Console.WriteLine("Unpatched OK. PASS");
    }
    static int Main(){try{Test();return 0;}catch(Exception e){Console.WriteLine(e);return 1;}}
}
