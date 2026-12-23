using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using YH.AssetManage;

namespace Tests
{
    public class AssetManagerTest
	{
        AssetManager m_AssetManager;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            Debug.Log("OneTimeSetUp");
			m_AssetManager = AssetManager.Instance;
            m_AssetManager.Init();
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            Debug.Log("OneTimeTearDown");
            m_AssetManager.Clean();
        }

        [SetUp]
        public void SetUp()
        {
            Debug.Log("Setup");
        }

        [TearDown]
        public void TearDown()
        {
            Debug.Log("TearDown");

            m_AssetManager.UnloadUnuseds();
        }

        [Test]
        public void CleanThenInitStartsWithEmptyCaches()
        {
            var asset = new AssetReference(null, 1);
            bool disposed = false;
            asset.onDispose += _ => disposed = true;
            m_AssetManager.referenceManager.AddAssetReference(asset);

            m_AssetManager.Clean();
            m_AssetManager.Init();

            Assert.IsTrue(disposed);
            Assert.IsEmpty(m_AssetManager.assets);
            Assert.IsEmpty(m_AssetManager.assetBundles);
        }

#if !UNITY_EDITOR || ASSET_BUNDLE_LOADER
        [Test]
        public void TaggedBundleSurvivesCacheClearUntilBothSyncCallersRelease()
        {
            const int tag = 7;
            var info = m_AssetManager.infoManager.GetAssetInfo("Assets/ArtResources/Prefabs/MyPrefab.prefab");
            Assert.IsNotNull(info);
            var first = m_AssetManager.LoadAssetBundleSync(info.bunldeId, tag, true);
            var second = m_AssetManager.LoadAssetBundleSync(info.bunldeId, 0, false);
            Assert.AreSame(first, second);
            Assert.IsTrue(m_AssetManager.referenceManager.IsAssetBundleCached(first));

            m_AssetManager.UnloadUnuseds(tag);
            Assert.IsFalse(m_AssetManager.referenceManager.IsAssetBundleCached(first));
            first.Release();
            Assert.IsTrue(second.assetBundle != null);
            second.Release();
            Assert.IsFalse(m_AssetManager.assetBundles.ContainsKey(info.bunldeId));
            Assert.IsTrue(second.assetBundle == null);
        }
#endif
    }
}
