using NUnit.Framework;
using YH.AssetManage;
using YH.xxHash;

namespace Tests
{
    public class LoaderCacheTests
    {
        ReferenceManager references;
        LoaderManager loaders;

        [SetUp]
        public void SetUp()
        {
            references = new ReferenceManager();
            references.Init();
            loaders = new LoaderManager();
            loaders.Init(null, null, references);
        }

        [Test]
        public void SyncBundleHitsRetainEachCallerAcrossCacheClear()
        {
            var bundle = new AssetBundleReference(null, 1);
            references.AddAssetBundleReference(bundle, true);

            var first = loaders.LoadAssetBundleSync(1, 0, true);
            var second = loaders.LoadAssetBundleSync(1, 0, false);
            Assert.AreSame(bundle, first);
            Assert.AreSame(bundle, second);

            references.UnloadUnusedBundles();
            Assert.IsTrue(references.TryGetAssetBundle(1, out _));
            first.Release();
            Assert.IsTrue(references.TryGetAssetBundle(1, out _));
            second.Release();
            Assert.IsFalse(references.TryGetAssetBundle(1, out _));
        }

        [Test]
        public void BundleHitWithoutCacheRequestPreservesExistingCache()
        {
            var bundle = new AssetBundleReference(null, 1);
            references.AddAssetBundleReference(bundle, true);

            loaders.LoadAssetBundleSync(1, 0, false).Release();
            Assert.IsTrue(references.TryGetAssetBundle(1, out _));
            references.UncacheAssetBundle(1);
            Assert.IsFalse(references.TryGetAssetBundle(1, out _));
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void AssetHitRestoresCacheAfterExplicitUncache(bool byHash, bool asyncLoad)
        {
            const string path = "Assets/Tests/Retained.prefab";
            ulong hash = xxHash64.ComputeHash(path);
            var asset = new AssetReference(null, hash);
            asset.Retain();
            references.AddAssetReference(asset);
            references.UncacheAsset(asset);

            AssetReference loaded = null;
            if (asyncLoad)
            {
                if (byHash)
                    loaders.LoadAssetAsync(hash, 0, null, true, ar => loaded = ar);
                else
                    loaders.LoadAssetAsync(path, 0, null, true, ar => loaded = ar);
            }
            else
            {
                loaded = byHash ? loaders.LoadAssetSync(hash, 0, null) : loaders.LoadAssetSync(path, 0, null);
            }

            Assert.AreSame(asset, loaded);
            asset.Release();
            Assert.IsTrue(references.TryGetAsset(hash, out _));
            references.UncacheAsset(hash);
            Assert.IsFalse(references.TryGetAsset(hash, out _));
        }
    }
}
