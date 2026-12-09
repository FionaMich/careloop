using System.Security.Cryptography;
using System.Text;
using CareLoop.EpicIntegration.Domain;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace CareLoop.EpicIntegration.Tests;

public sealed class PkceTests
{
    [Fact]
    public void Matches_the_RFC_7636_appendix_B_vector()
    {
        Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", Pkce.Challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));
    }

    [Property(MaxTest = 200)]
    public Property A_fresh_verifier_is_valid_and_its_challenge_is_the_unpadded_base64url_sha256()
    {
        return Prop.ForAll(Arb.From(Gen.Fresh(Pkce.NewVerifier)), verifier =>
        {
            var expected = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return (Pkce.IsValidVerifier(verifier) && verifier.Length == 86 && Pkce.Challenge(verifier) == expected && !expected.Contains('='))
                .Label($"verifier {verifier}");
        });
    }

    [Property(MaxTest = 200)]
    public Property Only_unreserved_strings_of_43_to_128_characters_are_valid_verifiers(NonNull<string> candidate)
    {
        var s = candidate.Get;
        var unreserved = s.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~');
        return (Pkce.IsValidVerifier(s) == (unreserved && s.Length is >= 43 and <= 128)).ToProperty();
    }

    [Fact]
    public void Two_verifiers_never_repeat()
    {
        var verifiers = Enumerable.Range(0, 1000).Select(_ => Pkce.NewVerifier()).ToHashSet();
        Assert.Equal(1000, verifiers.Count);
    }
}
