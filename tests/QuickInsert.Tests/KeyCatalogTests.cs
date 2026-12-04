using System.Collections.Generic;
using QuickInsert.Models;
using Xunit;

namespace QuickInsert.Tests
{
    public sealed class KeyCatalogTests
    {
        [Fact]
        public void AllKeys_ShouldContainExact36StandardKeysInExpectedOrder()
        {
            IList<KeyDefinition> keys = KeyCatalog.GetAllKeys();

            Assert.Equal(36, keys.Count);
            Assert.Equal("1", keys[0].KeyId);
            Assert.Equal("9", keys[8].KeyId);
            Assert.Equal("0", keys[9].KeyId);
            Assert.Equal("A", keys[10].KeyId);
            Assert.Equal("Z", keys[35].KeyId);

            HashSet<string> seen = new HashSet<string>();
            for (int i = 0; i < keys.Count; i++)
            {
                Assert.True(seen.Add(keys[i].KeyId));
                Assert.True(KeyCatalog.IsSupportedKeyId(keys[i].KeyId));
            }
        }

        [Fact]
        public void TryResolveKeyId_ShouldSupportMainDigitsLettersAndOptionalNumPad()
        {
            string keyId;

            Assert.True(KeyCatalog.TryResolveKeyId(0x31, false, out keyId));
            Assert.Equal("1", keyId);

            Assert.True(KeyCatalog.TryResolveKeyId(0x30, false, out keyId));
            Assert.Equal("0", keyId);

            Assert.True(KeyCatalog.TryResolveKeyId(0x41, false, out keyId));
            Assert.Equal("A", keyId);

            // 小键盘 1 (0x61) 在开启小键盘同步时映射到 "1"，关闭时放行
            Assert.True(KeyCatalog.TryResolveKeyId(0x61, true, out keyId));
            Assert.Equal("1", keyId);

            Assert.False(KeyCatalog.TryResolveKeyId(0x61, false, out keyId));
            Assert.Null(keyId);

            // 非 36 键（如空格 0x20）不映射
            Assert.False(KeyCatalog.TryResolveKeyId(0x20, true, out keyId));
        }

        [Fact]
        public void ToggleHotkeyResolution_ShouldSupportBuiltInOptionsAndFallbackToF8()
        {
            Assert.Equal(0x75, KeyCatalog.ResolveToggleHotkeyVk("F6"));
            Assert.Equal(0x76, KeyCatalog.ResolveToggleHotkeyVk("F7"));
            Assert.Equal(0x77, KeyCatalog.ResolveToggleHotkeyVk("F8"));
            Assert.Equal(0x78, KeyCatalog.ResolveToggleHotkeyVk("F9"));
            Assert.Equal(0x79, KeyCatalog.ResolveToggleHotkeyVk("F10"));
            Assert.Equal(0x91, KeyCatalog.ResolveToggleHotkeyVk("ScrollLock"));
            Assert.Equal(0x13, KeyCatalog.ResolveToggleHotkeyVk("Pause"));

            Assert.Equal("F8", KeyCatalog.NormalizeToggleHotkeyName("UnknownKey"));
            Assert.Equal(0x77, KeyCatalog.ResolveToggleHotkeyVk(""));
        }
    }
}
