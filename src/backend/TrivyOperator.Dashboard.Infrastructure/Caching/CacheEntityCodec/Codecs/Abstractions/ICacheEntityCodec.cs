namespace TrivyOperator.Dashboard.Infrastructure.Caching.CacheEntityCodec.Codecs.Abstractions;

public interface ICacheEntityCodec
{
    string CodecName { get; }
    byte[] Encode<T>(T data);
    T Decode<T>(byte[] data);
}
