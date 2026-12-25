using System.Security.Cryptography;
using System.Text;
using GuardianGate.Service;
using Xunit;

public class UpdateSignatureTests
{
    private static readonly Version V = new(0, 6, 1);
    private static readonly string Sha = new string('a', 32) + new string('b', 32);

    private static (string pub, string sig) Signed(Version v, string sha)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var sig = key.SignData(Encoding.UTF8.GetBytes(UpdateSignature.Message(v, sha)), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        return (Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()), Convert.ToBase64String(sig));
    }

    [Fact]
    public void TheMessageNamesVersionAndChecksum() =>
        Assert.Equal("GuardianGate-Setup 0.6.1 " + Sha, UpdateSignature.Message(V, Sha));

    [Fact]
    public void AValidSignatureVerifies()
    {
        var (pub, sig) = Signed(V, Sha);
        Assert.True(UpdateSignature.Verify(pub, V, Sha, sig));
    }

    [Fact]
    public void AnythingChangedFails()
    {
        var (pub, sig) = Signed(V, Sha);
        var otherSha = "c" + Sha[1..];
        Assert.False(UpdateSignature.Verify(pub, V, otherSha, sig));
        Assert.False(UpdateSignature.Verify(pub, new Version(0, 6, 2), Sha, sig));
        var (otherKey, _) = Signed(V, Sha);
        Assert.False(UpdateSignature.Verify(otherKey, V, Sha, sig));
    }

    [Fact]
    public void AnEmptyKeyOrGarbageFails()
    {
        var (pub, sig) = Signed(V, Sha);
        Assert.False(UpdateSignature.Verify("", V, Sha, sig));
        Assert.False(UpdateSignature.Verify(pub, V, Sha, "not base64!"));
        Assert.False(UpdateSignature.Verify("not base64!", V, Sha, sig));
        Assert.False(UpdateSignature.Verify(pub, V, Sha, ""));
        Assert.False(UpdateSignature.Verify(Convert.ToBase64String(new byte[] { 1, 2, 3 }), V, Sha, sig));
    }

    [Fact]
    public void TheBuiltInKeyIsEitherThePlaceholderOrAValidKey()
    {
        // An empty key refuses every update; a set key must be a readable P-256 public key.
        if (UpdateKey.PublicKey.Length == 0) return;
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(UpdateKey.PublicKey), out _);
        Assert.Equal(256, key.KeySize);
    }
}
