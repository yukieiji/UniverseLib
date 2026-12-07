#if CPP
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UniverseLib.Runtime.Il2Cpp;
using System.Runtime.InteropServices;

#if INTEROP
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.Injection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using IL2CPPType = Il2CppInterop.Runtime.Il2CppType;
#else
using UnhollowerRuntimeLib;
using UnhollowerBaseLib;
using UnhollowerBaseLib.Attributes;
using IL2CPPType = UnhollowerRuntimeLib.Il2CppType;
#endif

#nullable enable

// Sengaja tetap memakai namespace UniverseLib (bukan UniverseLib.Runtime.Il2Cpp)
// agar kompatibel dengan pemanggilan UniverseLib.AssetBundle di UniversalUI & mod lain.
#pragma warning disable IDE0130
namespace UniverseLib;
#pragma warning restore IDE0130

/// <summary>
/// Replacement class for AssetBundles in case they were stripped by the game.
/// </summary>
public class AssetBundle : UnityEngine.Object
{
    static AssetBundle()
    {
        ClassInjector.RegisterTypeInIl2Cpp<AssetBundle>();
    }

    // ~~~~~~~~~~~~ Static ~~~~~~~~~~~~

    // AssetBundle.LoadFromFile(string path)

    internal delegate IntPtr d_LoadFromFile(IntPtr path, uint crc, ulong offset);
    private delegate IntPtr d_LoadFromFile_Injected(ref ManagedSpanWrapper path, uint crc, ulong offset);

    [HideFromIl2Cpp]
    public static AssetBundle? LoadFromFile(string path) => LoadFromFile(path, 0u, 0UL);

    [HideFromIl2Cpp]
    public static AssetBundle? LoadFromFile(string path, uint crc) => LoadFromFile(path, crc, 0UL);

    [HideFromIl2Cpp]
    public static AssetBundle? LoadFromFile(string path, uint crc, ulong offset)
    {
        IntPtr? ptr = null;
        if (ICallManager.TryGetICallUnreliable<d_LoadFromFile_Injected>(
                out var iCallInjected,
                "UnityEngine.AssetBundle::LoadFromFile_Internal_Injected",
                "UnityEngine.AssetBundle::LoadFromFile_Injected"))
        {
            IntPtr gcHandle = ManagedSpanWrapper.Invoke(path, span => iCallInjected!.Invoke(ref span, crc, offset));
            ptr = (gcHandle != IntPtr.Zero) ? gcHandle.GetTargetPtr() : null;
        }
        else if (ICallManager.TryGetICallUnreliable<d_LoadFromFile>(
                out var iCallLegacy,
                "UnityEngine.AssetBundle::LoadFromFile_Internal",
                "UnityEngine.AssetBundle::LoadFromFile"))
        {
            ptr = iCallLegacy?.Invoke(IL2CPP.ManagedStringToIl2Cpp(path), crc, offset);
        }

        return ptr.HasValue && ptr.Value != IntPtr.Zero ? new AssetBundle(ptr.Value) : null;
    }

    // AssetBundle.LoadFromMemory(byte[] binary)

    private delegate IntPtr d_LoadFromMemory(IntPtr binary, uint crc);
    private delegate IntPtr d_LoadFromMemory_Injected(ref ManagedSpanWrapper binary, uint crc);

    private delegate void d_ValidateLoadFromStream(IntPtr stream);
    private delegate IntPtr d_LoadFromStream(IntPtr stream, uint crc, uint managedReadBufferSize);

    [HideFromIl2Cpp]
    public static AssetBundle? LoadFromMemory(byte[] binary, uint crc = 0)
    {
        IntPtr? ptr;

        // 1. Unity 6+ ICall (ManagedSpanWrapper + GCHandle return)
        if (ICallManager.TryGetICallUnreliable<d_LoadFromMemory_Injected>(
                out var loadFromMemoryInjected,
                "UnityEngine.AssetBundle::LoadFromMemory_Internal_Injected",
                "UnityEngine.AssetBundle::LoadFromMemory_Injected"))
        {
            IntPtr gcHandle = ManagedSpanWrapper.Invoke(binary, span => loadFromMemoryInjected!.Invoke(ref span, crc));
            ptr = (gcHandle != IntPtr.Zero) ? gcHandle.GetTargetPtr() : null;
            if (ptr.HasValue && ptr.Value != IntPtr.Zero)
                return new AssetBundle(ptr.Value);
        }

        // 2. Legacy Unity (< 6) LoadFromMemory ICall
        Il2CppStructArray<byte>? il2cppArray = null;
        if (ICallManager.TryGetICallUnreliable<d_LoadFromMemory>(
                out var loadFromMemoryLegacy,
                "UnityEngine.AssetBundle::LoadFromMemory_Internal",
                "UnityEngine.AssetBundle::LoadFromMemory"))
        {
            il2cppArray = new Il2CppStructArray<byte>(binary);
            ptr = loadFromMemoryLegacy?.Invoke(il2cppArray.Pointer, crc);
            if (ptr.HasValue && ptr.Value != IntPtr.Zero)
                return new AssetBundle(ptr.Value);
        }

        // 3. Fallback: LoadFromStream (Unity 6 _Injected & Legacy)
        try
        {
            bool hasStreamInjected = ICallManager.TryGetICallUnreliable<d_LoadFromStream>(
                out var loadFromStreamInjected,
                "UnityEngine.AssetBundle::LoadFromStreamInternal_Injected",
                "UnityEngine.AssetBundle::LoadFromStream_Injected");

            d_LoadFromStream? loadFromStreamLegacy = null;
            bool hasStreamLegacy = !hasStreamInjected && ICallManager.TryGetICallUnreliable<d_LoadFromStream>(
                out loadFromStreamLegacy,
                "UnityEngine.AssetBundle::LoadFromStreamInternal",
                "UnityEngine.AssetBundle::LoadFromStream");

            if (hasStreamInjected || hasStreamLegacy)
            {
                il2cppArray ??= new Il2CppStructArray<byte>(binary);
                Il2CppSystem.IO.MemoryStream il2CppStream = new();
                il2CppStream.Write(il2cppArray, 0, il2cppArray.Length);
                il2CppStream.Flush();
                try { il2CppStream.Position = 0; } catch { }

                IntPtr streamPtr = il2CppStream.ToIl2CppPointer();

                if (ICallManager.TryGetICallUnreliable<d_ValidateLoadFromStream>(
                        out var validateStream,
                        "UnityEngine.AssetBundle::ValidateLoadFromStream"))
                {
                    validateStream?.Invoke(streamPtr);
                }

                if (hasStreamInjected)
                {
                    IntPtr gcHandle = loadFromStreamInjected!.Invoke(streamPtr, crc, 0);
                    ptr = (gcHandle != IntPtr.Zero) ? gcHandle.GetTargetPtr() : null;
                }
                else
                {
                    ptr = loadFromStreamLegacy?.Invoke(streamPtr, crc, 0);
                }

                if (ptr.HasValue && ptr.Value != IntPtr.Zero)
                    return new AssetBundle(ptr.Value);
            }
        }
        catch (Exception ex)
        {
            Universe.LogWarning($"LoadFromStream fallback failed: {ex.Message}");
        }

        // 4. Last-resort fallback: Write to temp file and load via LoadFromFile
        try
        {
            string tempPath = Path.Combine(Path.GetTempPath(), $"UniverseLib_AssetBundle_{crc}_{binary.Length}.bundle");
            if (!File.Exists(tempPath) || new FileInfo(tempPath).Length != binary.Length)
                File.WriteAllBytes(tempPath, binary);

            var fileBundle = LoadFromFile(tempPath, crc, 0UL);
            if (fileBundle != null)
                return fileBundle;
        }
        catch (Exception ex)
        {
            Universe.LogWarning($"LoadFromFile temp fallback failed: {ex.Message}");
        }

        return null;
    }

    // AssetBundle.GetAllLoadedAssetBundles()

    public delegate IntPtr d_GetAllLoadedAssetBundles_Native();

    [HideFromIl2Cpp]
    public static AssetBundle[] GetAllLoadedAssetBundles()
    {
        IntPtr? ptr =
            ICallManager.GetICall<d_GetAllLoadedAssetBundles_Native>("UnityEngine.AssetBundle::GetAllLoadedAssetBundles_Native")?.Invoke();

        return ptr.HasValue && ptr.Value != IntPtr.Zero ? (AssetBundle[])new Il2CppReferenceArray<AssetBundle>(ptr.Value) : [];
    }

    // ~~~~~~~~~~~~ Instance ~~~~~~~~~~~~

    public readonly IntPtr m_bundlePtr = IntPtr.Zero;
    public readonly IntPtr m_bundlePtr_Injected = IntPtr.Zero;

    public AssetBundle(IntPtr ptr) : base(ptr)
    {
        m_bundlePtr = ptr;
        m_bundlePtr_Injected = Marshal.ReadIntPtr(m_bundlePtr + 0x10); // Skip the Il2CppObject header + read the REAL object ptr from there.
    }

    // LoadAllAssets()

    internal delegate IntPtr d_LoadAssetWithSubAssets_Internal(IntPtr _this, IntPtr name, IntPtr type);
    private delegate IntPtr d_LoadAssetWithSubAssets_Internal_Injected(IntPtr _this, ref ManagedSpanWrapper name, IntPtr type);

    [HideFromIl2Cpp]
    public UnityEngine.Object[] LoadAllAssets()
    {
        IntPtr? ptr;
        if (ICallManager.TryGetICall<d_LoadAssetWithSubAssets_Internal_Injected>("UnityEngine.AssetBundle::LoadAssetWithSubAssets_Internal_Injected", out var icall))
        {
            IntPtr gcHandle = ManagedSpanWrapper.Invoke(string.Empty, span => icall!.Invoke(m_bundlePtr_Injected, ref span, IL2CPPType.Of<UnityEngine.Object>().Pointer));
            ptr = (gcHandle != IntPtr.Zero) ? Marshal.ReadIntPtr(gcHandle) : null;
        }
        else
        {
            ptr = ICallManager.GetICall<d_LoadAssetWithSubAssets_Internal>("UnityEngine.AssetBundle::LoadAssetWithSubAssets_Internal")
                ?.Invoke(m_bundlePtr, IL2CPP.ManagedStringToIl2Cpp(""), IL2CPPType.Of<UnityEngine.Object>().Pointer);
        }

        return ptr.HasValue && ptr.Value != IntPtr.Zero ? (UnityEngine.Object[])new Il2CppReferenceArray<UnityEngine.Object>(ptr.Value) : [];
    }

    // LoadAsset<T>(string name, Type type)

    internal delegate IntPtr d_LoadAsset_Internal(IntPtr _this, IntPtr name, IntPtr type);
    private delegate IntPtr d_LoadAsset_Internal_Injected(IntPtr _this, ref ManagedSpanWrapper name, IntPtr type);

    [HideFromIl2Cpp]
    public T? LoadAsset<T>(string name) where T : UnityEngine.Object
    {
        IntPtr? ptr;
        if (ICallManager.TryGetICall<d_LoadAsset_Internal_Injected>("UnityEngine.AssetBundle::LoadAsset_Internal_Injected", out var icall))
        {
            IntPtr gcHandle = ManagedSpanWrapper.Invoke(name, span => icall!.Invoke(m_bundlePtr_Injected, ref span, IL2CPPType.Of<T>().Pointer));
            ptr = (gcHandle != IntPtr.Zero) ? Marshal.ReadIntPtr(gcHandle) : null;
        }
        else
        {
            ptr = ICallManager.GetICall<d_LoadAsset_Internal>("UnityEngine.AssetBundle::LoadAsset_Internal")
                ?.Invoke(m_bundlePtr, IL2CPP.ManagedStringToIl2Cpp(name), IL2CPPType.Of<T>().Pointer);
        }

        return ptr.HasValue && ptr.Value != IntPtr.Zero ? new UnityEngine.Object(ptr.Value).TryCast<T>() : null;
    }

    // Unload(bool unloadAllLoadedObjects);

    internal delegate void d_Unload(IntPtr _this, bool unloadAllLoadedObjects);

    [HideFromIl2Cpp]
    public void Unload(bool unloadAllLoadedObjects)
    {
        if (ICallManager.TryGetICall<d_Unload>("UnityEngine.AssetBundle::Unload_Injected", out var unloadInjected))
        {
            unloadInjected?.Invoke(m_bundlePtr_Injected, unloadAllLoadedObjects);
            return;
        }

        var targetPtr = ICallManager.TryGetICall<d_LoadAsset_Internal_Injected>("UnityEngine.AssetBundle::LoadAsset_Internal_Injected", out var _) ?
            m_bundlePtr_Injected : m_bundlePtr;
        ICallManager.GetICall<d_Unload>("UnityEngine.AssetBundle::Unload")?.Invoke(targetPtr, unloadAllLoadedObjects);
    }
}
#endif