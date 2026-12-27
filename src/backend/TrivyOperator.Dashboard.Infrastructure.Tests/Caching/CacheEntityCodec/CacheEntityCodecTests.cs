using TrivyOperator.Dashboard.Infrastructure.Caching.CacheEntityCodec.Codecs.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Caching.CacheEntityCodec.Factories;
using TrivyOperator.Dashboard.Infrastructure.Trivy.PersistenceModels;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Caching.CacheEntityCodec;

// the name of the codec is stored next to the data, so data written with another one can still be read
public sealed class CacheEntityCodecTests
{
    private static readonly CacheEntityCodecFactory Factory = new();

    [Theory]
    [InlineData("Json")]
    [InlineData("MemoryPack")]
    [InlineData("BrotliJson")]
    [InlineData("BrotliMemoryPack")]
    public void Data_comes_back_as_it_was(string name)
    {
        ICacheEntityCodec codec = Factory.GetCacheEntityCodec(name);
        SecretPersistenceModel[] data =
        [
            .. Enumerable.Range(0, 100)
                .Select(i => new SecretPersistenceModel("category", $"rule-{i}", "HIGH", "ăîș €", "****", "/app")),
        ];

        Assert.Equal(name, codec.CodecName);
        Assert.Equal(data, codec.Decode<SecretPersistenceModel[]>(codec.Encode(data)));
        Assert.Empty(codec.Decode<SecretPersistenceModel[]>(codec.Encode(Array.Empty<SecretPersistenceModel>())));
    }

    // half of the data, or something else, must not look like a report without findings
    [Theory]
    [InlineData("Json")]
    [InlineData("MemoryPack")]
    [InlineData("BrotliJson")]
    [InlineData("BrotliMemoryPack")]
    public void Damaged_data_is_an_error(string name)
    {
        ICacheEntityCodec codec = Factory.GetCacheEntityCodec(name);
        byte[] data = codec.Encode(
            new[] { new SecretPersistenceModel("category", "rule", "HIGH", "title", "****", "/app"), }
        );

        Assert.ThrowsAny<Exception>(() => codec.Decode<SecretPersistenceModel[]>(data[..(data.Length / 2)]));
        Assert.ThrowsAny<Exception>(() => codec.Decode<SecretPersistenceModel[]>([]));
        Assert.ThrowsAny<Exception>(() => codec.Decode<SecretPersistenceModel[]>("{ made up }"u8.ToArray()));
    }

    [Fact]
    public void Unknown_codec_is_refused() =>
        Assert.Contains("Zip", Assert.Throws<ArgumentException>(() => Factory.GetCacheEntityCodec("Zip")).Message);
}