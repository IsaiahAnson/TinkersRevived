using System;
using System.Linq;
using System.Reflection;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>Loads one of the game's assets by its Addressables key: Addressables.LoadAssetAsync&lt;T&gt;(key).WaitForCompletion(),
    /// by reflection, because the build references only Unity's core module. Returns null when Addressables or the asset
    /// isn't there. Runs only at a run start or later (the game's assets are loaded by then).</summary>
    internal static class AddressableAsset
    {
        internal static T Load<T>(string key) where T : class
        {
            var addressables = Type.GetType("UnityEngine.AddressableAssets.Addressables, Unity.Addressables");
            var load = addressables?.GetMethods(BindingFlags.Public | BindingFlags.Static).FirstOrDefault(m => m.Name == "LoadAssetAsync"
                && m.IsGenericMethodDefinition && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(object));
            if (load == null) return null;
            var handle = load.MakeGenericMethod(typeof(T)).Invoke(null, new object[] { key });
            return handle?.GetType().GetMethod("WaitForCompletion", Type.EmptyTypes)?.Invoke(handle, null) as T;
        }
    }
}
