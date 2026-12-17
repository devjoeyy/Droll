using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Droll.Shared;

public static class SignInProof
{
    public static string NewSecret() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    public static string CodeVerifier(string secret, string certificateFingerprint) => Hash($"{secret}.{certificateFingerprint.ToUpperInvariant()}");

    public static string CodeChallenge(string codeVerifier) => Hash(codeVerifier);

    private static string Hash(string text) => Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
