// FDT patch: NoSwapchainStrategy disposes the textures it drops when the descriptor list shrinks.
using System.Collections;
using NUnit.Framework;
using Unity.Collections;
using Unity.XR.CoreUtils.Collections;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.XR.ARSubsystems;

namespace UnityEngine.XR.ARFoundation.Tests
{
    public sealed class FdtNoSwapchainStrategyTests
    {
        private const int Count = 4;
        private Texture2D[] _sources;

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("External texture wrappers require a graphics device.");
            _sources = new Texture2D[Count];
            for (var i = 0; i < Count; i++)
            {
                _sources[i] = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                _sources[i].Apply();
            }
        }

        [TearDown]
        public void TearDown()
        {
            if (_sources == null)
                return;
            foreach (var source in _sources)
                Object.DestroyImmediate(source);
        }

        [UnityTest]
        public IEnumerator Shrink_DestroysDroppedTextures_AndKeepsCopiedOnes()
        {
            ISwapchainStrategy strategy = new NoSwapchainStrategy();

            // 4 descriptors.
            var four = Update(strategy, 4);
            Assert.That(four.Length, Is.EqualTo(4));

            // 4 -> 2: the last two wrappers are dropped and must release their textures.
            var two = Update(strategy, 2);
            yield return null;
            Assert.That(two[0], Is.SameAs(four[0]), "A copied wrapper keeps its texture.");
            Assert.That(two[1], Is.SameAs(four[1]), "A copied wrapper keeps its texture.");
            Assert.That(four[0] != null && four[1] != null, Is.True, "Copied textures stay alive.");
            Assert.That(four[2] == null, Is.True, "A dropped texture is destroyed.");
            Assert.That(four[3] == null, Is.True, "A dropped texture is destroyed.");

            // 2 -> 4: new wrappers for the regrown slots, the kept two unchanged.
            var again = Update(strategy, 4);
            yield return null;
            Assert.That(again[0], Is.SameAs(four[0]));
            Assert.That(again[1], Is.SameAs(four[1]));
            Assert.That(again[2] != null && again[3] != null, Is.True, "Regrown slots get live textures.");

            // 4 -> 0: everything is released.
            Update(strategy, 0);
            yield return null;
            foreach (var texture in again)
                Assert.That(texture == null, Is.True, "Shrinking to zero destroys every texture.");

            strategy.Dispose();
            LogAssert.NoUnexpectedReceived();
        }

        private Texture[] Update(ISwapchainStrategy strategy, int count)
        {
            var descriptors = new NativeArray<XRTextureDescriptor>(count, Allocator.Temp);
            try
            {
                for (var i = 0; i < count; i++)
                {
                    var source = _sources[i];
                    descriptors[i] = new XRTextureDescriptor(source.GetNativeTexturePtr(), source.width, source.height, 1,
                        source.format, Shader.PropertyToID("_FdtShrinkTest" + i), 1, XRTextureType.Texture2D);
                }

                strategy.TryUpdateTexturesForFrame(descriptors, out ReadOnlyListSpan<IUpdatableTexture> updatable);
                var textures = new Texture[updatable.Count];
                for (var i = 0; i < updatable.Count; i++)
                    textures[i] = updatable[i].texture;
                return textures;
            }
            finally
            {
                descriptors.Dispose();
            }
        }
    }
}
