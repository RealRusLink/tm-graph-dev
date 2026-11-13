using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace tm_graph_src.Services;

public class StatelessHashService : IStatelessHashService
{
    public string Hash<T>(T data)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(data);
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    public bool Verify<T>(T data, string hash)
    {
        var expected = Encoding.UTF8.GetBytes(Hash(data));
        var actual = Encoding.UTF8.GetBytes(hash);
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }
}

public interface IStatelessHashService
{
    public string Hash<T>(T data);
    public bool Verify<T>(T data, string hash);
}
