using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace DummyWar.Multiplayer
{
    /// <summary>
    /// Registers unmanaged Steamworks callbacks without Steamworks.NET.
    /// CCallbackBase on x64 is: vtable pointer (8), uint8 flags (1),
    /// int callback id (4), then our context/size fields.
    /// </summary>
    internal static class SteamCallback
    {
        private const int VtableEntries = 3;
        private const int ObjectSize = 24;

        private static readonly Dictionary<int, Action<IntPtr>> handlers =
            new Dictionary<int, Action<IntPtr>>();
        private static readonly List<IntPtr> objects = new List<IntPtr>();

        private static IntPtr vtable;
        private static RunCallbackDelegate runDelegate;
        private static RunResultCallbackDelegate runResultDelegate;
        private static GetCallbackSizeDelegate getSizeDelegate;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RunCallbackDelegate(IntPtr self, IntPtr param);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RunResultCallbackDelegate(
            IntPtr self, IntPtr param, [MarshalAs(UnmanagedType.I1)] bool ioFailure, ulong call);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetCallbackSizeDelegate(IntPtr self);

        public static bool Register(int callbackId, int callbackSize, Action<IntPtr> handler)
        {
            if (handler == null)
            {
                return false;
            }
            if (handlers.ContainsKey(callbackId))
            {
                handlers[callbackId] = handler;
                return true;
            }
            try
            {
                EnsureVtable();
                IntPtr obj = Marshal.AllocHGlobal(ObjectSize);
                unsafe
                {
                    byte* p = (byte*)obj.ToPointer();
                    *(IntPtr*)p = vtable;
                    p[IntPtr.Size] = 0; // m_nCallbackFlags
                    *(int*)(p + IntPtr.Size + 4) = callbackId;
                    *(int*)(p + IntPtr.Size + 8) = callbackId; // context
                    *(int*)(p + IntPtr.Size + 12) = callbackSize;
                }
                handlers[callbackId] = handler;
                objects.Add(obj);
                SteamNative.SteamAPI_RegisterCallback(obj, callbackId);
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Warn("Steam callback registration failed (" + callbackId + "): " + ex.Message);
                return false;
            }
        }

        public static void UnregisterAll()
        {
            foreach (IntPtr obj in objects)
            {
                try
                {
                    SteamNative.SteamAPI_UnregisterCallback(obj);
                }
                catch
                {
                }
            }
            objects.Clear();
            handlers.Clear();
        }

        private static void EnsureVtable()
        {
            if (vtable != IntPtr.Zero)
            {
                return;
            }
            runDelegate = OnRun;
            runResultDelegate = OnRunResult;
            getSizeDelegate = OnGetSize;
            IntPtr run = Marshal.GetFunctionPointerForDelegate(runDelegate);
            IntPtr runResult = Marshal.GetFunctionPointerForDelegate(runResultDelegate);
            IntPtr getSize = Marshal.GetFunctionPointerForDelegate(getSizeDelegate);
            vtable = Marshal.AllocHGlobal(IntPtr.Size * VtableEntries);
            unsafe
            {
                byte* p = (byte*)vtable.ToPointer();
                *(IntPtr*)p = run;
                *(IntPtr*)(p + IntPtr.Size) = runResult;
                *(IntPtr*)(p + IntPtr.Size * 2) = getSize;
            }
        }

        private static unsafe void OnRun(IntPtr self, IntPtr param)
        {
            try
            {
                int context = *(int*)((byte*)self.ToPointer() + IntPtr.Size + 8);
                Action<IntPtr> handler;
                if (handlers.TryGetValue(context, out handler))
                {
                    handler(param);
                }
            }
            catch (Exception ex)
            {
                Plugin.Warn("Steam callback handler failed: " + ex.Message);
            }
        }

        private static void OnRunResult(IntPtr self, IntPtr param, bool ioFailure, ulong call)
        {
        }

        private static unsafe int OnGetSize(IntPtr self)
        {
            return *(int*)((byte*)self.ToPointer() + IntPtr.Size + 12);
        }
    }
}
