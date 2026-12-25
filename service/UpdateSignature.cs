using System.Security.Cryptography;
using System.Text;

namespace GuardianGate.Service;

// The signature on a release. The owner signs "GuardianGate-Setup <version> <sha256 of the setup file>" with a
// P-256 key that never leaves his PC; the release carries the signature as GuardianGate-Setup.exe.sig (base64,
// DER). PCs check it with the public key built into the program (UpdateKey.PublicKey), so whoever can publish
// a release on GitHub still cannot make PCs run a setup file the owner did not sign.
// This file is also compiled into tools/ReleaseSigner, so both sides use the same message.
public static class UpdateSignature
{
    public static string Message(Version version, string sha256Hex) =>
        $"GuardianGate-Setup {version} {sha256Hex.Trim().ToLowerInvariant()}";

    // False on an empty key, unreadable key or signature, or a signature that does not match.
    public static bool Verify(string publicKeyBase64, Version version, string sha256Hex, string signatureBase64)
    {
        if (string.IsNullOrWhiteSpace(publicKeyBase64) || string.IsNullOrWhiteSpace(signatureBase64)) return false;
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKeyBase64.Trim()), out _);
            if (key.KeySize != 256) return false;
            return key.VerifyData(Encoding.UTF8.GetBytes(Message(version, sha256Hex)), Convert.FromBase64String(signatureBase64.Trim()),
                HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        }
        catch (Exception) { return false; }
    }
}
