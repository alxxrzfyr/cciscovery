using System.Security.Cryptography;

namespace CCIScovery.Web.Helpers;

/// <summary>Generates compact, unambiguous check-in codes for event attendance tickets.</summary>
public static class CheckInTokenGenerator
{
    public const int Length = 6;
    public const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public static string Generate() => RandomNumberGenerator.GetString(Alphabet, Length);
}
