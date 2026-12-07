#if CPP
using System;
using System.Runtime.InteropServices;

namespace UniverseLib.Runtime.Il2Cpp;

// New struct needed for Unity 6 function calls.
[StructLayout(LayoutKind.Sequential)]
public struct ManagedSpanWrapper
{
    public unsafe void* begin;
    public int length;

    /// <summary>
    /// Pins a string and creates a ManagedSpanWrapper using the pinned pointer
    /// </summary>
    internal static unsafe IntPtr Invoke(string str, Func<ManagedSpanWrapper, IntPtr> act)
    {
        fixed (char* charPtr = str) // Pins the string to char*
        {
            // Create the new ManagedSpanWrapper
            var span = new ManagedSpanWrapper
            {
                begin = charPtr,
                length = str?.Length ?? 0
            };

            // Invoke Func while string is still pinned
            return act.Invoke(span);
        }
    }

    /// <summary>
    /// Pins a byte array and creates a ManagedSpanWrapper using the pinned pointer
    /// </summary>
    internal static unsafe IntPtr Invoke(byte[] data, Func<ManagedSpanWrapper, IntPtr> act)
    {
        fixed (byte* bytePtr = data) // Pins the byte array to byte*
        {
            // Create the new ManagedSpanWrapper
            var span = new ManagedSpanWrapper
            {
                begin = bytePtr,
                length = data?.Length ?? 0
            };

            // Invoke Func while byte array is still pinned
            return act.Invoke(span);
        }
    }
}
#endif