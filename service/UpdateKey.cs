namespace GuardianGate.Service;

// The public half of the release signing key (base64 SubjectPublicKeyInfo, P-256). Written by
// `installer\new-signing-key.ps1`. While it is empty, every update is refused.
public static class UpdateKey
{
    public const string PublicKey = "";
}
