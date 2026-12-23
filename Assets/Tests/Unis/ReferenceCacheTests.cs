using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using YH.AssetManage;

namespace Tests
{
    public class ReferenceCacheTests
    {
        ReferenceManager references;

        [SetUp]
        public void SetUp()
        {
            references = new ReferenceManager();
            references.Init();
        }

        [TearDown]
        public void TearDown()
        {
            references.Clean();
        }

        [Test]
        public void UnloadDropsCacheEvenWhenAssetHasAnOwnerAndSharedDependencies()
        {
            var dependency = new AssetBundleReference(null, 3);
            var first = new AssetBundleReference(null, 1);
            var second = new AssetBundleReference(null, 2);
            first.AddDependency(dependency);
            second.AddDependency(dependency);
            references.AddAssetBundleReference(first, true);
            references.AddAssetBundleReference(second, true);
            references.AddAssetBundleReference(dependency, true);
            var asset = new AssetReference(null, 1) { assetBundleReference = first };
            asset.Retain();
            references.AddAssetReference(asset);

            references.UnloadUnuseds();
            references.UnloadUnuseds();
            Assert.AreSame(asset, references.assets[1]);
            Assert.AreSame(first, references.assetBundles[1]);
            Assert.IsFalse(references.assetBundles.ContainsKey(2));
            Assert.AreSame(dependency, references.assetBundles[3]);

            asset.Release();
            Assert.IsEmpty(references.assets);
            Assert.IsEmpty(references.assetBundles);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TaggedUnloadDropsOnlyMatchingCacheReferences(bool removeTag)
        {
            var asset = new AssetReference(null, 1);
            var bundle = new AssetBundleReference(null, 1);
            asset.AddTag(7);
            bundle.AddTag(7);
            asset.Retain();
            bundle.Retain();
            references.AddAssetReference(asset);
            references.AddAssetBundleReference(bundle, true);
            var other = new AssetReference(null, 2);
            other.AddTag(8);
            references.AddAssetReference(other);
            references.AddAssetBundleReference(new AssetBundleReference(null, 2), true);

            references.UnloadUnuseds(7, removeTag);
            Assert.AreEqual(!removeTag, asset.HaveTag(7));
            Assert.AreEqual(!removeTag, bundle.HaveTag(7));
            asset.Release();
            bundle.Release();
            Assert.IsFalse(references.assets.ContainsKey(1));
            Assert.IsFalse(references.assetBundles.ContainsKey(1));
            Assert.AreSame(other, references.assets[2]);
            Assert.IsTrue(references.assetBundles.ContainsKey(2));
        }

        [Test]
        public void UncacheAllAllowsDisposalToRemoveEntriesDuringRelease()
        {
            for (ulong id = 1; id <= 3; ++id)
            {
                references.AddAssetReference(new AssetReference(null, id));
                references.AddAssetBundleReference(new AssetBundleReference(null, id), true);
            }

            references.UncacheAll();
            references.UncacheAll();
            Assert.IsEmpty(references.assets);
            Assert.IsEmpty(references.assetBundles);
        }

        [Test]
        public void CacheHoldsOneReferencePerObjectAcrossRepeatedCalls()
        {
            var asset = new AssetReference(null, 1);
            var bundle = new AssetBundleReference(null, 1);
            asset.Retain();
            bundle.Retain();
            references.AddAssetReference(asset);
            references.AddAssetBundleReference(bundle, false);
            Assert.IsTrue(references.IsAssetCached(asset));
            Assert.IsFalse(references.IsAssetBundleCached(bundle));

            references.CacheAsset(asset);
            references.CacheAssetBundle(bundle);
            references.CacheAssetBundle(bundle);
            references.UncacheAsset(asset);
            references.UncacheAsset(1);
            references.UncacheAssetBundle(1);
            references.UncacheAssetBundle(bundle);

            Assert.IsFalse(references.IsAssetCached(asset));
            Assert.IsFalse(references.IsAssetBundleCached(bundle));
            Assert.AreSame(asset, references.assets[1]);
            Assert.AreSame(bundle, references.assetBundles[1]);
            asset.Release();
            bundle.Release();
            Assert.IsEmpty(references.assets);
            Assert.IsEmpty(references.assetBundles);
        }

        [Test]
        public void CacheAddedDuringDisposalSurvivesTheCurrentClear()
        {
            var first = new AssetReference(null, 1);
            var second = new AssetReference(null, 2);
            references.AddAssetReference(first);
            references.AddAssetReference(second);
            // 无论集合先释放哪一项，回调都重新缓存另一项。
            first.onDispose += _ => references.CacheAsset(second);
            second.onDispose += _ => references.CacheAsset(first);

            references.UncacheAll();
            Assert.AreEqual(1, references.assets.Count);
            references.UncacheAll();
            Assert.IsEmpty(references.assets);
        }

        [Test]
        public void AssetDisposalCanRestoreABundleCacheDuringUnload()
        {
            var asset = new AssetReference(null, 1);
            var bundle = new AssetBundleReference(null, 2);
            references.AddAssetReference(asset);
            references.AddAssetBundleReference(bundle, true);
            asset.onDispose += _ => references.CacheAssetBundle(bundle);

            references.UnloadUnuseds();
            Assert.IsTrue(references.IsAssetBundleCached(bundle));
            Assert.AreSame(bundle, references.assetBundles[2]);
        }

        [Test]
        public void CleanReleasesOnlyTheCacheAndDetachesOldReferences()
        {
            var oldAsset = new AssetReference(null, 1);
            oldAsset.Retain();
            bool disposed = false;
            oldAsset.onDispose += _ => disposed = true;
            references.AddAssetReference(oldAsset);
            references.Clean();
            Assert.IsFalse(disposed);

            references.Init();
            var replacement = new AssetReference(null, 1);
            references.AddAssetReference(replacement);
            oldAsset.Release();
            Assert.IsTrue(disposed);
            Assert.AreSame(replacement, references.assets[1]);
        }

        [UnityTest]
        public IEnumerator DestroyedWeakOwnerIsCollectedAfterCacheWasCleared()
        {
            var owner = new GameObject("Cache owner");
            var asset = new AssetReference(null, 1);
            var bundle = new AssetBundleReference(null, 1);
            asset.Retain(owner);
            bundle.Retain(owner);
            references.AddAssetReference(asset);
            references.AddAssetBundleReference(bundle, true);
            references.UncacheAll();
            Object.Destroy(owner);
            yield return null;

            references.UnloadUnuseds();
            Assert.IsEmpty(references.assets);
            Assert.IsEmpty(references.assetBundles);
        }
    }
}
