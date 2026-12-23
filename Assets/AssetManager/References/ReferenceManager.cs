using System.Collections.Generic;
using UnityEngine;

namespace YH.AssetManage
{
	public class ReferenceManager : IReferenceManager
	{
		// 字典只用于查找。每个缓存集合为其中的每个对象持有一份引用。
		readonly HashSet<AssetReference> m_CachedAssets = new HashSet<AssetReference>();
		readonly HashSet<AssetBundleReference> m_CachedBundles = new HashSet<AssetBundleReference>();

		public Dictionary<ulong, AssetReference> assets { get; set; }
		public Dictionary<ulong, AssetBundleReference> assetBundles { get; set; }

		public void Init()
		{
			if (assets != null && assetBundles != null)
				Clean();

			assets = new Dictionary<ulong, AssetReference>();
			assetBundles = new Dictionary<ulong, AssetBundleReference>();
		}

		public void Clean()
		{
			// 业务仍在持有的资源可以晚于管理器释放。
			foreach (var asset in assets.Values)
				asset.onDispose -= RemoveAssetReference;
			foreach (var bundle in assetBundles.Values)
				bundle.onDispose -= RemoveAssetBundleReference;

			assets.Clear();
			assetBundles.Clear();
			UncacheAll();
		}

		public bool TryGetAsset(ulong assetPathHash, out AssetReference ar)
		{
			return assets.TryGetValue(assetPathHash, out ar);
		}

		public bool TryGetAsset(string assetPath, out AssetReference ar)
		{
			if (string.IsNullOrEmpty(assetPath))
			{
				ar = null;
				return false;
			}
			return TryGetAsset(xxHash.xxHash64.ComputeHash(assetPath), out ar);
		}

		public void AddAssetReference(AssetReference ar)
		{
			if (ar == null)
				return;

			assets.TryGetValue(ar.id, out var previous);
			if (previous != ar)
			{
				if (previous != null)
					RemoveAssetReference(previous);
				assets[ar.id] = ar;
				ar.onDispose += RemoveAssetReference;
			}
			CacheAsset(ar);
		}

		public void RemoveAssetReference(AssetReference ar)
		{
			if (assets.TryGetValue(ar.id, out var current) && current == ar)
			{
				assets.Remove(ar.id);
				ar.onDispose -= RemoveAssetReference;
				UncacheAsset(ar);
			}
		}

		public bool TryGetAssetBundle(ulong assetBundlePath, out AssetBundleReference abr)
		{
			return assetBundles.TryGetValue(assetBundlePath, out abr);
		}

		public void AddAssetBundleReference(AssetBundleReference abr, bool cache)
		{
			if (abr == null)
				return;

			assetBundles.TryGetValue(abr.id, out var previous);
			if (previous != abr)
			{
				if (previous != null)
					RemoveAssetBundleReference(previous);
				assetBundles[abr.id] = abr;
				abr.onDispose += RemoveAssetBundleReference;
			}
			if (cache)
				CacheAssetBundle(abr);
		}

		public void RemoveAssetBundleReference(AssetBundleReference abr)
		{
			if (assetBundles.TryGetValue(abr.id, out var current) && current == abr)
			{
				assetBundles.Remove(abr.id);
				abr.onDispose -= RemoveAssetBundleReference;
				UncacheAssetBundle(abr);
			}
		}

		public void CacheAsset(AssetReference ar)
		{
			if (ar == null || !assets.TryGetValue(ar.id, out var current) || current != ar)
				return;

			if (m_CachedAssets.Add(ar))
				ar.Retain();
		}

		public void CacheAssetBundle(AssetBundleReference abr)
		{
			if (abr == null || !assetBundles.TryGetValue(abr.id, out var current) || current != abr)
				return;

			if (m_CachedBundles.Add(abr))
				abr.Retain();
		}

		public bool IsAssetCached(AssetReference ar) => m_CachedAssets.Contains(ar);
		public bool IsAssetBundleCached(AssetBundleReference abr) => m_CachedBundles.Contains(abr);

		public void UncacheAsset(ulong assetName)
		{
			if (assets.TryGetValue(assetName, out var ar))
				UncacheAsset(ar);
		}

		public void UncacheAsset(AssetReference ar)
		{
			if (m_CachedAssets.Remove(ar))
				ar.Release();
		}

		public void UncacheAssetBundle(ulong assetBundleName)
		{
			if (assetBundles.TryGetValue(assetBundleName, out var abr))
				UncacheAssetBundle(abr);
		}

		public void UncacheAssetBundle(AssetBundleReference abr)
		{
			if (m_CachedBundles.Remove(abr))
				abr.Release();
		}

		public void UncacheAll()
		{
			ClearCaches();
		}

		// 两个集合都先移除本批缓存，再触发 Release。回调中新加的缓存留到下次清理。
		void ClearCaches(int? tag = null)
		{
			var cachedAssets = DetachCache(m_CachedAssets, tag);
			var cachedBundles = DetachCache(m_CachedBundles, tag);
			try
			{
				ReleaseCache(cachedAssets);
			}
			finally
			{
				ReleaseCache(cachedBundles);
			}
		}

		static List<T> DetachCache<T>(HashSet<T> cache, int? tag = null) where T : BaseReference
		{
			if (cache.Count == 0)
				return null;

			var pending = ListPool<T>.Get();
			if (!tag.HasValue)
			{
				pending.AddRange(cache);
				cache.Clear();
				return pending;
			}

			foreach (var item in cache)
			{
				if (item.HaveTag(tag.Value))
					pending.Add(item);
			}
			foreach (var item in pending)
				cache.Remove(item);
			return pending;
		}

		static void ReleaseCache<T>(List<T> pending) where T : BaseReference
		{
			if (pending == null)
				return;

			try
			{
				foreach (var item in pending)
					item.Release();
			}
			finally
			{
				ListPool<T>.Release(pending);
			}
		}

		// 弱引用的 Unity 对象销毁时不会主动调用 Release，清理时也要检查已退出缓存的资源。
		static void CollectUnused<T>(Dictionary<ulong, T> loaded, int? tag = null) where T : BaseReference
		{
			if (loaded.Count == 0)
				return;

			var pending = ListPool<T>.Get();
			try
			{
				foreach (var item in loaded.Values)
				{
					if ((!tag.HasValue || item.HaveTag(tag.Value)) && item.isUnused())
						pending.Add(item);
				}

				foreach (var item in pending)
					item.CheckRefCount();
			}
			finally
			{
				ListPool<T>.Release(pending);
			}
		}

		public void UnloadUnusedAssets()
		{
			ReleaseCache(DetachCache(m_CachedAssets));
			CollectUnused(assets);
		}

		public void UnloadUnusedAssets(int tag)
		{
			ReleaseCache(DetachCache(m_CachedAssets, tag));
			CollectUnused(assets, tag);
		}

		public void UnloadUnusedBundles()
		{
			ReleaseCache(DetachCache(m_CachedBundles));
			CollectUnused(assetBundles);
		}

		public void UnloadUnusedBundles(int tag)
		{
			ReleaseCache(DetachCache(m_CachedBundles, tag));
			CollectUnused(assetBundles, tag);
		}

		public void UnloadUnuseds()
		{
			ClearCaches();
			CollectUnused(assets);
			CollectUnused(assetBundles);
			Resources.UnloadUnusedAssets();
		}

		public void UnloadUnuseds(int tag, bool removeTag = true)
		{
			ClearCaches(tag);
			CollectUnused(assets, tag);
			CollectUnused(assetBundles, tag);
			if (removeTag)
				RemoveTags(tag);
			Resources.UnloadUnusedAssets();
		}

		public void RemoveTags(int tag)
		{
			RemoveAssetsTag(tag);
			RemoveAssetBundlesTag(tag);
		}

		protected void RemoveAssetsTag(int tag)
		{
			foreach (var asset in assets.Values)
				asset.RemoveTag(tag);
		}

		protected void RemoveAssetBundlesTag(int tag)
		{
			foreach (var bundle in assetBundles.Values)
				bundle.RemoveTag(tag);
		}

		public void BreakAssetsBundleReferenceAll()
		{
			foreach (var asset in m_CachedAssets)
				asset.ReleaseBundleReference();
		}

		public void BreakAssetBundleReferenceByTag(int tag)
		{
			foreach (var asset in m_CachedAssets)
			{
				if (asset.HaveTag(tag))
					asset.ReleaseBundleReference();
			}
		}
	}
}
