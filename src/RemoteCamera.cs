using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using CitiesHarmony.API;
using ColossalFramework;
using HarmonyLib;
using ICities;
using UnityEngine;

[assembly: AssemblyVersion("1.5.1.0")]
[assembly: AssemblyTitle("CS1 Remote Camera")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("CheckMono")]

namespace CS1RemoteCamera
{
    public sealed class Mod : IUserMod
    {
        static bool enabled;
        public string Name { get { return "Remote Camera Fix"; } }
        public string Description { get { return Language.Pick("Middle mouse rotation and FPS2 mouse look for RDP and Sunshine.","支持远程桌面和 Sunshine 串流下的中键旋转及 FPS2 第一人称转向。"); } }

        public void OnEnabled()
        {
            enabled=true;
            HarmonyHelper.DoOnHarmonyReady(Ready);
        }
        static void Ready()
        {
            if (!enabled) return;
            try { Patch.Install(); FpsPatch.TryInstall(); Debug.Log("[CS1RemoteCamera] Ready 1.5.1. RDP and Sunshine mouse fallback."); }
            catch (Exception e) { Debug.LogError("[CS1RemoteCamera] Patch skipped: "+e); }
        }
        public void OnDisabled()
        {
            enabled=false;
            if (HarmonyHelper.IsHarmonyInstalled) Patch.Remove();
            CameraInput.Reset();
        }
        public void OnSettingsUI(UIHelperBase helper)
        {
            var group=helper.AddGroup(Language.Pick("Remote Camera Fix - settings apply to this session","远程视角  ·  设置仅本次游戏有效"));
            group.AddDropdown(Language.Pick("Rotation input","鼠标旋转模式"),new[]{Language.Pick("Automatic (RDP / Sunshine)","自动（RDP / Sunshine）"),Language.Pick("Force compatibility mode","强制兼容（含 UU 远程）"),Language.Pick("Original game input","始终使用游戏原版")},
                CameraInput.Mode,delegate(int mode){ CameraInput.Mode=mode; CameraInput.Reset(); });
            group.AddCheckbox(Language.Pick("Fast rotation (v1.5 speed, 4×)","快速旋转（1.5 版速度，4 倍）"),CameraInput.FastRotation,delegate(bool fast){ CameraInput.FastRotation=fast; });
            group.AddSlider(Language.Pick("Rotation sensitivity","远程旋转速度倍率"),0.25f,3f,0.25f,CameraInput.Gain,delegate(float gain){ CameraInput.Gain=gain; });
            group.AddCheckbox(Language.Pick("Recenter the cursor while holding the middle button","远程按住中键时自动将指针移回游戏窗口中心"),CameraInput.Recenter,delegate(bool use){CameraInput.Recenter=use; CameraInput.Reset();});
            group.AddCheckbox(Language.Pick("Hide the cursor while recentering","自动回中时隐藏鼠标指针"),CameraInput.Hide,delegate(bool use){CameraInput.Hide=use; CameraInput.Reset();});
            group.AddCheckbox(Language.Pick("Return the cursor to its starting position on release","自动回中时，松开中键将指针放回按下位置"),CameraInput.Restore,delegate(bool use){CameraInput.Restore=use; CameraInput.Reset();});
            group.AddCheckbox(Language.Pick("Also allow F8 + mouse movement in remote mode","远程模式下也可按住 F8 移动鼠标旋转"),CameraInput.Alternate,delegate(bool use){CameraInput.Alternate=use;});
        }
    }

    // CameraController skips its mouse routine during modal dialogs and camera overrides.
    public sealed class CursorGuard : ThreadingExtensionBase
    {
        // FPSCamera may load after our OnEnabled callback.
        public override void OnCreated(IThreading threading) { base.OnCreated(threading); FpsPatch.TryInstall(); }
        public override void OnUpdate(float realTimeDelta,float simulationTimeDelta) { CameraInput.Watch(); }
        public override void OnReleased() { CameraInput.Reset(); base.OnReleased(); }
    }

    internal struct GameArea
    {
        internal IntPtr handle;
        internal int left,top,width,height;
        internal bool Inside(int x,int y)
        {
            return handle!=IntPtr.Zero && x>=left && x<left+width && y>=top && y<top+height;
        }
        internal bool Same(GameArea other)
        {
            return handle==other.handle && left==other.left && top==other.top &&
                width==other.width && height==other.height;
        }
    }

    internal sealed class CursorOrigin
    {
        GameArea area;
        int x,y,frame;
        bool valid;
        internal bool Holding { get; private set; }
        internal bool Valid { get { return valid; } }
        internal bool Expired(int tick) { return Holding && tick!=frame && tick!=frame+1; }
        internal void Cancel() { Holding=valid=false; }
        internal void Hold(GameArea window,int px,int py,int tick)
        {
            if(!Holding)
            {
                area=window; x=px; y=py;
                valid=area.Inside(x,y);
                Holding=true;
            }
            else if(!area.Same(window) || Expired(tick))
                valid=false;
            frame=tick;
        }
        internal bool Release(GameArea current,int px,int py,int tick,out int targetX,out int targetY)
        {
            targetX=x; targetY=y;
            bool move=Holding && valid && (tick==frame || tick==frame+1) &&
                current.Same(area) && current.Inside(px,py) && current.Inside(x,y);
            Cancel();
            return move;
        }
    }

    internal static class Windows
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Point { public int x,y; }
        [StructLayout(LayoutKind.Sequential)]
        struct Rect { public int left,top,right,bottom; }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window,out Rect rect);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window,ref Point point);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
        [DllImport("Wtsapi32.dll",ExactSpelling=true)]
        static extern bool WTSQuerySessionInformationW(IntPtr server,int session,int info,out IntPtr data,out int bytes);
        [DllImport("Wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr data);
        [DllImport("Wtsapi32.dll",ExactSpelling=true)]
        static extern bool WTSEnumerateProcessesW(IntPtr server,int reserved,int version,out IntPtr rows,out int count);
        [DllImport("kernel32.dll")] static extern bool ProcessIdToSessionId(uint pid,out int session);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

        internal static bool Rdp()
        {
            IntPtr data=IntPtr.Zero; int size;
            try
            {
                // WTS_CURRENT_SESSION, WTSClientProtocolType. 0 is console and 2 is RDP.
                if (WTSQuerySessionInformationW(IntPtr.Zero,-1,16,out data,out size) && size>=2 && data!=IntPtr.Zero)
                    return Marshal.ReadInt16(data)==2;
            }
            catch (Exception) {}
            finally { if (data!=IntPtr.Zero) WTSFreeMemory(data); }
            try { return GetSystemMetrics(0x1000)!=0; } catch (Exception) { return false; }
        }
        internal static bool SunshineInSession()
        {
            IntPtr rows=IntPtr.Zero;
            try
            {
                int session,count;
                if(!ProcessIdToSessionId(GetCurrentProcessId(),out session) || session<=0 ||
                    !WTSEnumerateProcessesW(IntPtr.Zero,0,1,out rows,out count) || rows==IntPtr.Zero) return false;
                // WTS_PROCESS_INFOW contains two DWORDs followed by two pointers.
                int stride=8+2*IntPtr.Size;
                for(int i=0;i<count;i++)
                {
                    int offset=i*stride;
                    int hostSession=Marshal.ReadInt32(rows,offset);
                    if(hostSession!=session) continue;
                    IntPtr name=Marshal.ReadIntPtr(rows,offset+8);
                    if(name!=IntPtr.Zero && (Marshal.ReadInt16(name)=='s' || Marshal.ReadInt16(name)=='S') &&
                        StreamProbe.Matches(session,hostSession,Marshal.PtrToStringUni(name))) return true;
                }
            }
            catch(Exception) {}
            finally { if(rows!=IntPtr.Zero) WTSFreeMemory(rows); }
            return false;
        }
        internal static bool Middle()
        {
            try { return GetAsyncKeyState(4)<0; } catch (Exception) { return false; }
        }
        internal static bool Foreground(out GameArea area)
        {
            area=new GameArea();
            IntPtr hwnd=GetForegroundWindow();
            uint pid; Rect rect;
            Point origin=new Point();
            if(hwnd==IntPtr.Zero || GetWindowThreadProcessId(hwnd,out pid)==0 ||
                pid!=GetCurrentProcessId() || !GetClientRect(hwnd,out rect) || !ClientToScreen(hwnd,ref origin))
                return false;
            area.handle=hwnd; area.left=origin.x; area.top=origin.y;
            area.width=rect.right-rect.left; area.height=rect.bottom-rect.top;
            return area.width>=160 && area.height>=120;
        }
        internal static bool ReturnCursor(CursorOrigin start,int frame)
        {
            try
            {
                GameArea area; Point p; int tx,ty;
                return Foreground(out area) && GetCursorPos(out p) &&
                    start.Release(area,p.x,p.y,frame,out tx,out ty) &&
                    GetForegroundWindow()==area.handle && !Middle() && SetCursorPos(tx,ty);
            }
            catch(Exception) { return false; }
            finally { start.Cancel(); }
        }
        internal static bool Center(Motion drag,float px,float py,float now,CursorOrigin start,int frame)
        {
            try
            {
                GameArea area;
                if(!Foreground(out area)) { start.Cancel(); return false; }
                // Motion uses positive Y up. Save the original point in Windows screen coordinates.
                start.Hold(area,(int)px,-(int)py,frame);
                return Recenter(drag,area,px,py,now,true);
            }
            catch(Exception) { return false; }
        }
        internal static bool Recenter(Motion drag,GameArea area,float px,float py,float now,bool requireMiddle)
        {
            if(!drag.NeedsCenter((int)px-area.left,-(int)py-area.top,area.width,area.height,now)) return false;
            int cx=area.left+area.width/2, cy=area.top+area.height/2;
            Point current;
            if(!GetCursorPos(out current) || !area.Inside(current.x,current.y) ||
                (requireMiddle && !Middle()) || GetForegroundWindow()!=area.handle || !SetCursorPos(cx,cy)) return false;
            drag.Centered(cx,-cy,now);
            return true;
        }
        internal static bool Position(out float x,out float y)
        {
            try
            {
                Point p;
                if (GetCursorPos(out p)) { x=p.x; y=-p.y; return true; }
            }
            catch (Exception) {}
            Vector3 fallback=Input.mousePosition;
            x=fallback.x; y=fallback.y;
            return false;
        }
    }

    internal sealed class Motion
    {
        // Retain the original middle-button response for both remote cameras.
        internal const float ClassicSensitivity=0.025f;
        bool tracking,native;
        int frame;
        float x,y,otherX,otherY,lastWarp,warpDistance2;
        bool started,warped;
        internal float dx,dy;
        internal void End() { tracking=warped=started=false; dx=dy=0; }
        internal bool NeedsCenter(int localX,int localY,int width,int height,float now)
        {
            if (!tracking || !native || width<160 || height<120 || localX<0 || localX>=width ||
                localY<0 || localY>=height || (warped && now-lastWarp<0.12f)) return false;
            int ax=Math.Abs(localX-width/2), ay=Math.Abs(localY-height/2);
            return started ? ax+ay>0 : ax>=width/4 || ay>=height/4;
        }
        internal void Centered(int cx,int cy,float now)
        {
            // mstsc may deliver samples that were already in transit before the warp.
            warpDistance2=(x-cx)*(x-cx)+(y-cy)*(y-cy);
            otherX=x; otherY=y; x=cx; y=cy; lastWarp=now; warped=true;
        }
        internal void Move(float px,float py,bool fromWindows,int tick,float gain,bool fresh,float now=0f)
        {
            dx=dy=0;
            started=!tracking || fresh || fromWindows!=native || tick!=frame+1;
            if(started) warped=false;
            else
            {
                float a=px-x,b=py-y;
                if(warped && now-lastWarp<0.35f)
                {
                    float ox=px-otherX,oy=py-otherY;
                    // Ordinary steps can pass the old point again during a long drag.
                    float step2=a*a+b*b;
                    if(step2>=warpDistance2*0.25f && ox*ox+oy*oy < step2*0.36f)
                    {
                        // Follow the nearer of the old and recentered coordinates.
                        otherX=x; otherY=y; a=ox; b=oy;
                    }
                }
                // Ignore cursor warps after a reconnect, resolution change or monitor switch.
                if (Math.Abs(a)<=480 && Math.Abs(b)<=480)
                {
                    float scale=CameraInput.FastRotation ? ClassicSensitivity*4f : ClassicSensitivity;
                    dx=a*scale*gain;
                    dy=b*scale*gain;
                }
            }
            x=px; y=py; frame=tick; native=fromWindows; tracking=true;
        }
    }

    // Observe a single stock middle-button gesture before touching the pointer.
    // Sunshine can stay resident even when a physical mouse is in use.
    internal sealed class StreamProbe
    {
        GameArea window;
        int x,y,lastX,lastY,frame,steps;
        bool tracking,skip;
        internal bool Using { get; private set; }
        internal bool Watching { get { return tracking || Using; } }
        internal static bool Matches(int game,int host,string name)
        {
            return game>0 && game==host && String.Equals(name,"sunshine.exe",StringComparison.OrdinalIgnoreCase);
        }
        internal void End() { tracking=skip=Using=false; }
        internal bool Expired(int tick) { return Watching && tick!=frame && tick!=frame+1; }
        internal bool Observe(GameArea area,int px,int py,int tick,bool nativeMotion,Func<bool> host)
        {
            if(Using) return true;
            if(Expired(tick)) End();
            frame=tick;
            if(skip) return false;
            if(nativeMotion || !area.Inside(px,py) || (tracking && !window.Same(area)))
            { skip=true; return false; }
            if(!tracking)
            {
                tracking=true; window=area; x=lastX=px; y=lastY=py; steps=0;
                return false;
            }
            if(Math.Abs(px-lastX)>480 || Math.Abs(py-lastY)>480) { skip=true; return false; }
            if(px!=lastX || py!=lastY) steps++;
            lastX=px; lastY=py;
            if(steps<3 || Math.Max(Math.Abs(px-x),Math.Abs(py-y))<12) return false;
            Using=host();
            skip=!Using;
            return Using;
        }
        internal void SavePress(CursorOrigin start) { if(Using) start.Hold(window,x,y,frame); }
        internal void Continue(int tick) { frame=tick; }
    }

    internal static class CameraInput
    {
        internal static int Mode;
        internal static bool Alternate;
        internal static bool Recenter=true;
        internal static bool Restore=true;
        internal static bool Hide=true;
        static readonly CursorOrigin Start=new CursorOrigin();
        static readonly StreamProbe Probe=new StreamProbe();
        static readonly Func<bool> Host=Windows.SunshineInSession;
        static bool streamLogged;
        internal static float Gain=1f;
        internal static bool FastRotation;
        internal static readonly Motion Drag=new Motion();
        internal static bool Active;
        static bool rdp,logged,centerLogged,returnLogged,returned,hidden;
        static float checkAt=-1;
        internal static bool NextVisible(bool hide,bool visible,ref bool owned)
        {
            if(hide && visible) { owned=true; return false; }
            if(!hide && owned) { owned=false; return true; }
            return visible;
        }
        static void Visibility(bool hide)
        {
            if(!hide && !hidden) return;
            bool visible=Cursor.visible;
            bool desired=NextVisible(hide,visible,ref hidden);
            if(desired!=visible) Cursor.visible=desired;
        }
        static void Cancel()
        {
            Visibility(false); Drag.End(); Start.Cancel(); Probe.End(); Active=returned=false;
        }
        internal static void YieldCursor()
        {
            // FPS2 is about to set visibility itself. Never show or restore a
            // stale middle-button cursor after the first-person view takes over.
            if(!hidden && !Active && !Start.Holding && !Probe.Watching && !returned) return;
            hidden=false;
            Cancel();
        }
        internal static void Watch()
        {
            if((Start.Holding || hidden || Probe.Watching) && (!Application.isFocused || Start.Expired(Time.frameCount) || Probe.Expired(Time.frameCount) ||
                ColossalFramework.UI.UIView.HasModalInput())) Cancel();
        }
        internal static void Reset() { Cancel(); FpsInput.Reset(); logged=centerLogged=returnLogged=streamLogged=false; checkAt=-1; }
        internal static bool Select(int mode,bool remote) { return mode==1 || (mode==0 && remote); }
        internal static bool Remote(float now)
        {
            if (Mode==0 && (now>=checkAt || checkAt-now>2.1f))
            {
                bool next=Windows.Rdp();
                if (next!=rdp || checkAt<0)
                {
                    Cancel(); FpsInput.Reset(); logged=false;
                    Debug.Log("[CS1RemoteCamera] "+(next?"RDP detected":"Local input, Sunshine fallback on standby"));
                }
                rdp=next; checkAt=now+2f;
            }
            return Select(Mode,rdp);
        }
        public static bool Pressed(SavedInputKey binding)
        {
            bool held=binding.IsPressed();
            float now=Time.realtimeSinceStartup;
            Active=returned=false;
            if (!Remote(now))
            {
                if(Mode!=0 || !Application.isFocused || (int)binding.value!=(int)KeyCode.Mouse2)
                { Cancel(); return held; }
                int tick=Time.frameCount;
                if(Probe.Expired(tick) || Input.GetMouseButtonDown(2)) Cancel();
                if(Probe.Using) Probe.Continue(tick);
                else
                {
                    if(!held || !Windows.Middle() || Cursor.lockState!=CursorLockMode.None || !Cursor.visible)
                    { Cancel(); return held; }
                    GameArea area; float sx,sy;
                    if(!Windows.Foreground(out area) || !Windows.Position(out sx,out sy))
                    { Cancel(); return held; }
                    bool nativeMotion=Input.GetAxis("Mouse X")!=0f || Input.GetAxis("Mouse Y")!=0f;
                    if(!Probe.Observe(area,(int)sx,-(int)sy,tick,nativeMotion,Host)) return held;
                    if(Recenter) Probe.SavePress(Start);
                    if(!streamLogged)
                    {
                        Debug.Log("[CS1RemoteCamera] Sunshine fallback active: pointer moved with no Unity mouse delta.");
                        streamLogged=true;
                    }
                }
            }
            if (!Application.isFocused) { Cancel(); return false; }
            if(Start.Holding && !Windows.Middle())
            {
                returned=Restore && Windows.ReturnCursor(Start,Time.frameCount);
                Start.Cancel(); Drag.End(); Probe.End(); Visibility(false);
                if(returned && !returnLogged)
                {
                    returnLogged=true;
                    Debug.Log("[CS1RemoteCamera] Cursor restored to middle-button press position.");
                }
                return false;
            }
            bool secondary=!Probe.Using && Alternate && Input.GetKey(KeyCode.F8);
            // Only use the Windows middle-button fallback with the stock, unmodified binding.
            bool fallback=!held && (int)binding.value==(int)KeyCode.Mouse2 && Windows.Middle()
                && !Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.RightControl)
                && !Input.GetKey(KeyCode.LeftAlt) && !Input.GetKey(KeyCode.RightAlt)
                && !Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift);
            if (!held && !fallback && !secondary) { Cancel(); return false; }
            float x,y;
            bool native=Windows.Position(out x,out y);
            Drag.Move(x,y,native,Time.frameCount,Gain,Input.GetMouseButtonDown(2) || (secondary && Input.GetKeyDown(KeyCode.F8)),now);
            bool middleDrag=native && Recenter && (held || fallback) &&
                ((int)binding.value & 0x0fffffff)==(int)KeyCode.Mouse2;
            if(!middleDrag) Start.Cancel();
            if (middleDrag && Windows.Center(Drag,x,y,now,Start,Time.frameCount) && !centerLogged)
            {
                centerLogged=true;
                Debug.Log("[CS1RemoteCamera] Cursor recentered in game window.");
            }
            Visibility(Hide && Start.Valid);
            Active=true;
            if (!logged)
            {
                Debug.Log("[CS1RemoteCamera] Remote drag started ("+(secondary?"F8":fallback?"Windows middle":"game binding")+")");
                logged=true;
            }
            return true;
        }
        public static float Axis(string name)
        {
            if (!Active) return Input.GetAxis(name);
            return name=="Mouse X"?Drag.dx:Drag.dy;
        }
        public static float LockThreshold(ref Vector2 delta)
        {
            // The original magnitude test is used solely to hide and lock the cursor.
            return Active?0f:delta.magnitude;
        }
        public static Vector3 EdgePosition()
        {
            return Active || returned ? new Vector3(Screen.width*0.5f, Screen.height*0.5f,0) : Input.mousePosition;
        }
    }

    internal static class Patch
    {
        internal const string Owner="local.cs1.remotecamera";
        static Harmony instance;
        internal static Harmony Instance { get { return instance; } }
        internal static void Install()
        {
            if(instance!=null) return;
            var h=new Harmony(Owner);
            var method=AccessTools.Method(typeof(CameraController),"HandleMouseEvents",new[]{typeof(float)});
            if(method==null) throw new MissingMethodException("CameraController.HandleMouseEvents");
            try
            {
                h.Patch(method,transpiler:new HarmonyMethod(typeof(Patch),"Rewrite"));
                instance=h;
            }
            catch { h.UnpatchAll(Owner); throw; }
        }
        internal static void Remove() { if(instance!=null) { FpsPatch.Remove(); instance.UnpatchAll(Owner);instance=null; } }
        internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> source)
        {
            var codes=new List<CodeInstruction>(source);
            var changes=new Dictionary<int,string>();
            int x=0,y=0,key=0,threshold=0,edge=0;
            for(int i=1;i<codes.Count;i++)
            {
                MethodInfo m=codes[i].operand as MethodInfo;
                if(m==null || (codes[i].opcode!=OpCodes.Call && codes[i].opcode!=OpCodes.Callvirt)) continue;
                var prev=codes[i-1];
                var field=prev.operand as FieldInfo;
                if(m.DeclaringType==typeof(SavedInputKey) && m.Name=="IsPressed" && m.GetParameters().Length==0
                    && field!=null && field.Name=="m_cameraMouseRotate")
                { changes.Add(i,"Pressed");key++; }
                if(m.DeclaringType==typeof(Input) && m.Name=="GetAxis" && prev.opcode==OpCodes.Ldstr)
                {
                    if((string)prev.operand=="Mouse X") {changes.Add(i,"Axis");x++;}
                    if((string)prev.operand=="Mouse Y") {changes.Add(i,"Axis");y++;}
                }
                if(m.DeclaringType==typeof(Vector2) && m.Name=="get_magnitude" && i+2<codes.Count
                    && codes[i+1].opcode==OpCodes.Ldc_R4 && (float)codes[i+1].operand==0.05f
                    && (codes[i+2].opcode==OpCodes.Ble_Un || codes[i+2].opcode==OpCodes.Ble_Un_S))
                { changes.Add(i,"LockThreshold");threshold++; }
                if(m.DeclaringType==typeof(Input) && m.Name=="get_mousePosition")
                {changes.Add(i,"EdgePosition");edge++;}
            }
            if(key!=1 || x!=2 || y!=2 || threshold!=1 || edge!=1)
                throw new InvalidOperationException("Unrecognized mouse handler; leaving camera unchanged.");
            foreach(var item in changes)
            {
                codes[item.Key].opcode=OpCodes.Call;
                codes[item.Key].operand=typeof(CameraInput).GetMethod(item.Value);
            }
            return codes;
        }
    }
}
