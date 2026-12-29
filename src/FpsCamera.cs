using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using ColossalFramework.UI;

namespace CS1RemoteCamera
{
    // FPS2 calls these getters only for active mouse look. Its own branches
    // handle Ctrl, keyboard rotation, reset, sensitivity and axis inversion.
    internal static class FpsPatch
    {
        static MethodInfo target;
        internal static void TryInstall()
        {
            if(Patch.Instance==null || target!=null) return;
            try
            {
                foreach(var a in AppDomain.CurrentDomain.GetAssemblies())
                    if(a.GetName().Name=="FPSCamera")
                    {
                        Install(a);
                        Debug.Log("[CS1RemoteCamera] FPS2 mouse look ready: "+a.GetName().Version);
                        return;
                    }
            }
            catch(Exception e) { Debug.LogWarning("[CS1RemoteCamera] FPS2 input unchanged: "+e.Message); }
        }
        internal static void Install(Assembly assembly)
        {
            if(target!=null) return;
            var type=assembly.GetType("FPSCamera.Controller",true);
            var method=type.GetMethod("_GetInputOffsetAfterHandleInput",
                BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public,null,Type.EmptyTypes,null);
            if(method==null || method.ReturnType.FullName!="CSkyL.Transform.Offset")
                throw new MissingMethodException("FPSCamera.Controller input method");
            var rewrite=new HarmonyMethod(typeof(FpsPatch),"Rewrite");
            try { Patch.Instance.Patch(method,transpiler:rewrite); }
            catch { Patch.Instance.Unpatch(method,rewrite.method); throw; }
            target=method;
        }
        internal static void Remove() { target=null; FpsInput.Reset(); }

        internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> source)
        {
            var result=new List<CodeInstruction>();
            int cursor=0,x=0,y=0;
            foreach(var code in source)
            {
                result.Add(code);
                var m=code.operand as MethodInfo;
                if(code.opcode!=OpCodes.Call || m==null || m.DeclaringType==null ||
                    m.DeclaringType.FullName!="CSkyL.Game.Control") continue;
                if(m.Name=="ShowCursor")
                {
                    var args=m.GetParameters();
                    if(m.ReturnType!=typeof(void) || args.Length!=1 || args[0].ParameterType!=typeof(bool))
                        throw new InvalidOperationException("Unknown FPS2 cursor signature");
                    cursor++;
                    // Keep the original call and its requested visibility, including Ctrl.
                    // The first instruction retains any incoming branch labels.
                    code.operand=typeof(FpsInput).GetMethod("BeforeCursor");
                    result.Add(new CodeInstruction(OpCodes.Call,m));
                }
                if(m.ReturnType!=typeof(float) || m.GetParameters().Length!=0) continue;
                bool horizontal=m.Name=="get_MouseMoveHori";
                if(horizontal) x++;
                else if(m.Name=="get_MouseMoveVert") y++;
                else continue;
                if(cursor!=1 || x!=1 || y!=(horizontal?0:1)) throw new InvalidOperationException("Unknown FPS2 input order");
                result.Add(new CodeInstruction(OpCodes.Call,typeof(FpsInput).GetMethod(horizontal?"Horizontal":"Vertical")));
            }
            if(cursor!=1 || x!=1 || y!=1) throw new InvalidOperationException("Unknown FPS2 mouse input");
            return result;
        }
    }

    internal sealed class FpsMotion
    {
        internal readonly Motion Drag=new Motion();
        readonly StreamProbe probe=new StreamProbe();
        GameArea window;
        int frame;
        bool tracking;
        internal bool Using { get; private set; }
        internal void End()
        {
            tracking=Using=false;
            Drag.End();
            probe.End();
        }
        internal bool Sample(GameArea area,int px,int py,int tick,float now,bool remote,
            bool nativeMotion,Func<bool> host,float gain)
        {
            if(!area.Inside(px,-py)) { End(); return false; }
            if(tracking && (tick!=frame+1 || !window.Same(area))) End();
            tracking=true; window=area; frame=tick;
            if(!remote && !probe.Using)
            {
                // Local mouse look can last indefinitely. Restart observation
                // after native movement so a later remote connection can qualify.
                if(nativeMotion) { End(); return false; }
                if(!probe.Observe(area,px,-py,tick,false,host)) return false;
            }
            // FPS2 scales Unity axes by sensitivity * 0.2 (default 5).
            // Motion applies the same speed setting as middle-button rotation.
            Drag.Move(px,py,true,tick,gain,false,now);
            Using=true;
            return true;
        }
    }

    internal static class FpsInput
    {
        static readonly FpsMotion Look=new FpsMotion();
        static readonly Func<bool> Host=Windows.SunshineInSession;
        static bool logged,failed,blocked;
        internal static void Reset() { Look.End(); logged=failed=blocked=false; }
        public static bool BeforeCursor(bool show)
        {
            CameraInput.YieldCursor();
            if(show) Look.End();
            return show;
        }
        static float Block()
        {
            Look.End();
            blocked=true;
            return 0;
        }
        public static float Horizontal(float original)
        {
            blocked=false;
            if(failed || CameraInput.Mode==2) { Look.End(); return original; }
            try
            {
                float now=Time.realtimeSinceStartup;
                bool remote=CameraInput.Remote(now);
                if(!Application.isFocused || UIView.HasModalInput())
                {
                    if(remote || Look.Using) return Block();
                    Look.End(); return original;
                }
                if(Cursor.lockState==CursorLockMode.Locked)
                { Look.End(); return original; }
                bool native=!remote && !Look.Using && (original!=0 || Input.GetAxis("Mouse Y")!=0);
                GameArea area; float x,y;
                if(!Windows.Foreground(out area) || !Windows.Position(out x,out y) || !area.Inside((int)x,-(int)y))
                {
                    if(remote || Look.Using) return Block();
                    Look.End(); return original;
                }
                if(!Look.Sample(area,(int)x,(int)y,Time.frameCount,now,remote,native,Host,CameraInput.Gain))
                    return original;
                // This branch is only reached after FPS2 requested hidden mouse look.
                if(Cursor.visible) Cursor.visible=false;
                if(CameraInput.Recenter) Windows.Recenter(Look.Drag,area,x,y,now,false);
                if(!logged)
                {
                    Debug.Log("[CS1RemoteCamera] FPS2 remote mouse look active.");
                    logged=true;
                }
                return Look.Drag.dx;
            }
            catch(Exception e)
            {
                Look.End(); failed=true;
                Debug.LogWarning("[CS1RemoteCamera] FPS2 using native input: "+e.Message);
                return original;
            }
        }
        public static float Vertical(float original) { return blocked?0:Look.Using?Look.Drag.dy:original; }
    }
}
