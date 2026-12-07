#if CPP
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using System.Collections;
using UnityEngine.UI;
using UniverseLib.Input;
using UnityEngine.EventSystems;
using HarmonyLib;
using UniverseLib.Utility;
#if INTEROP
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
#else
using UnhollowerRuntimeLib;
using UnhollowerBaseLib;
#endif

namespace UniverseLib.Runtime.Il2Cpp
{
    internal class Il2CppProvider : RuntimeHelper
    {
        readonly AmbiguousMemberHandler<ColorBlock, Color> normalColor = new(true, true, "normalColor", "m_NormalColor");
        readonly AmbiguousMemberHandler<ColorBlock, Color> highlightedColor = new(true, true, "highlightedColor", "m_HighlightedColor");
        readonly AmbiguousMemberHandler<ColorBlock, Color> pressedColor = new(true, true, "pressedColor", "m_PressedColor");
        readonly AmbiguousMemberHandler<ColorBlock, Color> disabledColor = new(true, true, "disabledColor", "m_DisabledColor");

        internal delegate IntPtr d_LayerToName(int layer);
        private delegate void d_LayerToName_Injected(int layer, out ManagedSpanWrapper ret);

        internal delegate IntPtr d_FindObjectsOfTypeAll(IntPtr type);

        internal delegate void d_GetRootGameObjects(int handle, IntPtr list);

        internal delegate int d_GetRootCountInternal(int handle);

        // Cached reflection members for Unity 6 / 6.3+ compatibility
        private static bool s_sceneReflectionInit;
        private static PropertyInfo s_sceneHandleProp;
        private static FieldInfo s_sceneMHandleField;
        private static PropertyInfo s_sceneMHandleProp;
        private static MethodInfo s_handleToIntMethod;
        private static MethodInfo s_handleGetRawDataMethod;
        private static PropertyInfo s_sceneRootCountProp;
        private static MethodInfo s_sceneGetRootCountInternal;
        private static MethodInfo s_sceneGetRootGameObjectsNoArgs;
        private static MethodInfo s_sceneGetRootGameObjectsWithList;
        private static MethodInfo s_sceneGetRootGameObjectsInternal;

        private static bool s_layerReflectionInit;
        private static MethodInfo s_managedLayerToName;
        private static bool s_managedLayerToNameFailed;
        private static bool s_managedRootCountFailed;
        private static bool s_managedGetRootsNoArgsFailed;
        private static bool s_managedGetRootsWithListFailed;
        private static bool s_managedGetRootsInternalFailed;

        private static void InitSceneReflection()
        {
            if (s_sceneReflectionInit)
                return;

            s_sceneReflectionInit = true;

            try
            {
                Type sceneType = typeof(Scene);
                const BindingFlags instFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                const BindingFlags staticFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

                s_sceneHandleProp = sceneType.GetProperty("handle", instFlags);
                s_sceneMHandleField = sceneType.GetField("m_Handle", instFlags);
                s_sceneMHandleProp = sceneType.GetProperty("m_Handle", instFlags);
                s_sceneRootCountProp = sceneType.GetProperty("rootCount", instFlags);
                s_sceneGetRootCountInternal = sceneType.GetMethod("GetRootCountInternal", staticFlags);
                s_sceneGetRootGameObjectsInternal = sceneType.GetMethod("GetRootGameObjectsInternal", staticFlags);

                foreach (MethodInfo m in sceneType.GetMethods(instFlags))
                {
                    if (m.Name != "GetRootGameObjects")
                        continue;

                    ParameterInfo[] p = m.GetParameters();
                    if (p.Length == 0)
                        s_sceneGetRootGameObjectsNoArgs ??= m;
                    else if (p.Length == 1 && p[0].ParameterType == typeof(Il2CppSystem.Collections.Generic.List<GameObject>))
                        s_sceneGetRootGameObjectsWithList ??= m;
                }

                Type handleType = s_sceneMHandleField?.FieldType ?? s_sceneMHandleProp?.PropertyType ?? s_sceneHandleProp?.PropertyType;
                if (handleType != null && handleType != typeof(int))
                {
                    foreach (MethodInfo m in handleType.GetMethods(staticFlags))
                    {
                        if (m.Name is not ("op_Implicit" or "op_Explicit"))
                            continue;

                        ParameterInfo[] p = m.GetParameters();
                        if (p.Length == 1 && m.ReturnType == typeof(int) && p[0].ParameterType == handleType)
                        {
                            s_handleToIntMethod = m;
                            break;
                        }
                    }

                    s_handleGetRawDataMethod = handleType.GetMethod("GetRawData", instFlags, null, Type.EmptyTypes, null);
                }
            }
            catch (Exception ex)
            {
                Universe.LogWarning($"Exception initializing Scene reflection in Il2CppProvider: {ex.Message}");
            }
        }

        private static object GetRawSceneHandle(Scene scene)
        {
            InitSceneReflection();

            try
            {
                if (s_sceneHandleProp != null)
                    return s_sceneHandleProp.GetValue(scene);
                if (s_sceneMHandleField != null)
                    return s_sceneMHandleField.GetValue(scene);
                if (s_sceneMHandleProp != null)
                    return s_sceneMHandleProp.GetValue(scene);
            }
            catch { }

            return null;
        }

        private static int GetSceneHandleInt(Scene scene)
        {
            object raw = GetRawSceneHandle(scene);
            if (raw == null)
                return 0;

            if (raw is int intVal)
                return intVal;

            try
            {
                if (s_handleToIntMethod != null)
                    return (int)s_handleToIntMethod.Invoke(null, [raw]);

                if (s_handleGetRawDataMethod != null)
                {
                    object rawData = s_handleGetRawDataMethod.Invoke(raw, null);
                    if (rawData is ulong ul)
                        return unchecked((int)ul);
                    if (rawData is int i)
                        return i;
                }

                return raw.GetHashCode();
            }
            catch
            {
                return 0;
            }
        }

        protected internal override void OnInitialize()
        {
            new Il2CppTextureHelper();
        }

        /// <inheritdoc/>
        protected internal override Coroutine Internal_StartCoroutine(IEnumerator routine)
            => UniversalBehaviour.Instance.StartCoroutine(routine.WrapToIl2Cpp());

        /// <inheritdoc/>
        protected internal override void Internal_StopCoroutine(Coroutine coroutine)
            => UniversalBehaviour.Instance.StopCoroutine(coroutine);

        /// <inheritdoc/>
        protected internal override T Internal_AddComponent<T>(GameObject obj, Type type)
            => obj.AddComponent(Il2CppType.From(type)).TryCast<T>();

        /// <inheritdoc/>
        protected internal override ScriptableObject Internal_CreateScriptable(Type type)
            => ScriptableObject.CreateInstance(Il2CppType.From(type));

        /// <inheritdoc/>
        protected internal override void Internal_GraphicRaycast(GraphicRaycaster raycaster, PointerEventData data, List<RaycastResult> list)
        {
            Il2CppSystem.Collections.Generic.List<RaycastResult> il2cppList = new();

            raycaster.Raycast(data, il2cppList);

            if (il2cppList.Count > 0)
            {
                list.AddRange(il2cppList.ToArray());
            }
        }

        /// <inheritdoc/>
        protected internal override string Internal_LayerToName(int layer)
        {
            // 1. Primary: call managed LayerMask.LayerToName via reflection (uses Unity's native Unity 6 marshaller when unstripped)
            if (!s_layerReflectionInit)
            {
                s_layerReflectionInit = true;
                s_managedLayerToName = typeof(LayerMask).GetMethod(
                    "LayerToName",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    [typeof(int)],
                    null);
            }

            if (!s_managedLayerToNameFailed && s_managedLayerToName != null)
            {
                try
                {
                    return (string)s_managedLayerToName.Invoke(null, [layer]) ?? string.Empty;
                }
                catch
                {
                    s_managedLayerToNameFailed = true;
                }
            }

            // 2. Fallback: Legacy Unity (< 6) ICall
            if (ICallManager.TryGetICall<d_LayerToName>("UnityEngine.LayerMask::LayerToName", out var legacyICall))
            {
                IntPtr ptr = legacyICall.Invoke(layer);
                return ptr != IntPtr.Zero ? IL2CPP.Il2CppStringToManaged(ptr) : string.Empty;
            }

            // 3. Fallback: Unity 6+ _Injected ICall
            if (ICallManager.TryGetICall<d_LayerToName_Injected>("UnityEngine.LayerMask::LayerToName_Injected", out var injectedICall))
            {
                try
                {
                    injectedICall.Invoke(layer, out ManagedSpanWrapper ret);
                    unsafe
                    {
                        if (ret.begin != null && ret.length > 0 && ret.length < 4096)
                            return Marshal.PtrToStringUni((IntPtr)ret.begin, ret.length) ?? string.Empty;
                    }
                }
                catch { }
            }

            return string.Empty;
        }

        /// <inheritdoc/>
        protected internal override UnityEngine.Object[] Internal_FindObjectsOfTypeAll(Type type)
        {
            return new Il2CppReferenceArray<UnityEngine.Object>(
                    ICallManager.GetICallUnreliable<d_FindObjectsOfTypeAll>(
                        "UnityEngine.Resources::FindObjectsOfTypeAll",
                        "UnityEngine.ResourcesAPIInternal::FindObjectsOfTypeAll") // Unity 2020+ updated to this
                    .Invoke(Il2CppType.From(type).Pointer));
        }

        /// <inheritdoc/>
        protected internal override T[] Internal_FindObjectsOfTypeAll<T>()
        {
            return new Il2CppReferenceArray<T>(
                    ICallManager.GetICallUnreliable<d_FindObjectsOfTypeAll>(
                        "UnityEngine.Resources::FindObjectsOfTypeAll",
                        "UnityEngine.ResourcesAPIInternal::FindObjectsOfTypeAll") // Unity 2020+ updated to this
                    .Invoke(Il2CppType.From(typeof(T)).Pointer));
        }

        /// <inheritdoc/>
        protected internal override GameObject[] Internal_GetRootGameObjects(Scene scene)
        {
            InitSceneReflection();

            int handleInt = GetSceneHandleInt(scene);
            if (!scene.isLoaded || handleInt == -1)
            {
                return [];
            }

            // 1. Primary (version-agnostic, works on Unity 6.3+): Scene.GetRootGameObjects()
            if (!s_managedGetRootsNoArgsFailed && s_sceneGetRootGameObjectsNoArgs != null)
            {
                try
                {
                    object result = s_sceneGetRootGameObjectsNoArgs.Invoke(scene, null);
                    if (result is GameObject[] arr)
                        return arr;
                    if (result is Il2CppReferenceArray<GameObject> il2cppArr)
                        return (GameObject[])il2cppArr;
                }
                catch
                {
                    s_managedGetRootsNoArgsFailed = true;
                }
            }

            // 2. Fallback: Scene.GetRootGameObjects(List<GameObject>)
            if (!s_managedGetRootsWithListFailed && s_sceneGetRootGameObjectsWithList != null)
            {
                try
                {
                    int count = Internal_GetRootCount(scene);
                    Il2CppSystem.Collections.Generic.List<GameObject> list = count > 0 ? new(count) : new();
                    s_sceneGetRootGameObjectsWithList.Invoke(scene, [list]);
                    return list.ToArray();
                }
                catch
                {
                    s_managedGetRootsWithListFailed = true;
                }
            }

            // 3. Fallback: Scene.GetRootGameObjectsInternal via reflection (supports both int and SceneHandle)
            object rawHandle = GetRawSceneHandle(scene);
            if (!s_managedGetRootsInternalFailed && s_sceneGetRootGameObjectsInternal != null && rawHandle != null)
            {
                try
                {
                    ParameterInfo[] p = s_sceneGetRootGameObjectsInternal.GetParameters();
                    if (p.Length == 2 && p[0].ParameterType.IsAssignableFrom(rawHandle.GetType()))
                    {
                        int count = Internal_GetRootCount(scene);
                        Il2CppSystem.Collections.Generic.List<GameObject> list = count > 0 ? new(count) : new();
                        if (p[1].ParameterType.IsAssignableFrom(list.GetType()))
                        {
                            s_sceneGetRootGameObjectsInternal.Invoke(null, [rawHandle, list]);
                            return list.ToArray();
                        }
                    }
                    s_managedGetRootsInternalFailed = true;
                }
                catch
                {
                    s_managedGetRootsInternalFailed = true;
                }
            }

            // 4. Fallback: Legacy Unity (< 6.3) ICall
            if (rawHandle is int legacyHandle &&
                ICallManager.TryGetICall<d_GetRootGameObjects>("UnityEngine.SceneManagement.Scene::GetRootGameObjectsInternal", out var icall))
            {
                int count = GetRootCount(legacyHandle);
                if (count < 1)
                    return [];

                Il2CppSystem.Collections.Generic.List<GameObject> list = new(count);
                icall.Invoke(legacyHandle, list.Pointer);
                return list.ToArray();
            }

            // 5. Last-resort fallback (stripping-proof across all Unity versions): scan FindObjectsOfTypeAll
            UnityEngine.Object[] allObjects = Internal_FindObjectsOfTypeAll(typeof(GameObject));
            List<GameObject> roots = [];
            foreach (UnityEngine.Object obj in allObjects)
            {
                GameObject go = obj.TryCast<GameObject>();
                if (go != null && go.transform != null && go.transform.parent == null)
                {
                    Scene goScene = go.scene;
                    if (goScene.IsValid() && GetSceneHandleInt(goScene) == handleInt)
                        roots.Add(go);
                }
            }
            return [.. roots];
        }

        /// <inheritdoc/>
        protected internal override int Internal_GetRootCount(Scene scene)
        {
            InitSceneReflection();

            if (!s_managedRootCountFailed && s_sceneRootCountProp != null)
            {
                try
                {
                    return (int)s_sceneRootCountProp.GetValue(scene);
                }
                catch
                {
                    s_managedRootCountFailed = true;
                }
            }

            object rawHandle = GetRawSceneHandle(scene);
            if (s_sceneGetRootCountInternal != null && rawHandle != null)
            {
                try
                {
                    ParameterInfo[] p = s_sceneGetRootCountInternal.GetParameters();
                    if (p.Length == 1 && p[0].ParameterType.IsAssignableFrom(rawHandle.GetType()))
                        return (int)s_sceneGetRootCountInternal.Invoke(null, [rawHandle]);
                }
                catch { }
            }

            if (rawHandle is int legacyHandle)
                return GetRootCount(legacyHandle);

            return 0;
        }

        /// <summary>
        /// Gets the <see cref="Scene.rootCount"/> for the provided scene handle.
        /// </summary>
        protected internal static int GetRootCount(int sceneHandle)
        {
            if (ICallManager.TryGetICall<d_GetRootCountInternal>("UnityEngine.SceneManagement.Scene::GetRootCountInternal", out var icall))
                return icall.Invoke(sceneHandle);

            return 0;
        }

        /// <inheritdoc/>
        protected internal override void Internal_SetColorBlock(Selectable selectable, ColorBlock colorBlock)
        {
            try
            {
                AccessTools
                    .Property(typeof(Selectable), "m_Colors")
                    .SetValue(selectable, colorBlock, null);

                AccessTools
                    .Method(typeof(Selectable), "OnSetProperty")
                    .Invoke(selectable, ArgumentUtility.EmptyArgs);
            }
            catch (Exception ex)
            {
                Universe.LogWarning(ex);
            }
        }

        /// <inheritdoc/>
        protected internal override void Internal_SetColorBlock(Selectable selectable, Color? normal = null, Color? highlighted = null, Color? pressed = null, Color? disabled = null)
        {
            ColorBlock colors = selectable.colors;
            colors.colorMultiplier = 1;

            object boxedColors = colors;

            if (normal != null)
            {
                normalColor.SetValue(boxedColors, (Color)normal);
            }

            if (highlighted != null)
            {
                highlightedColor.SetValue(boxedColors, (Color)highlighted);
            }

            if (pressed != null)
            {
                pressedColor.SetValue(boxedColors, (Color)pressed);
            }

            if (disabled != null)
            {
                disabledColor.SetValue(boxedColors, (Color)disabled);
            }

            SetColorBlock(selectable, (ColorBlock)boxedColors);
        }
    }
}

namespace UniverseLib
{
    public static class Il2CppExtensions
    {
        public static void AddListener(this UnityEvent action, Action listener)
        {
            action.AddListener(listener);
        }

        public static void AddListener<T>(this UnityEvent<T> action, Action<T> listener)
        {
            action.AddListener(listener);
        }

        public static void RemoveListener(this UnityEvent action, Action listener)
        {
            action.RemoveListener(listener);
        }

        public static void RemoveListener<T>(this UnityEvent<T> action, Action<T> listener)
        {
            action.RemoveListener(listener);
        }

        public static void SetChildControlHeight(this HorizontalOrVerticalLayoutGroup group, bool value) => group.childControlHeight = value;
        public static void SetChildControlWidth(this HorizontalOrVerticalLayoutGroup group, bool value) => group.childControlWidth = value;
    }
}

#endif