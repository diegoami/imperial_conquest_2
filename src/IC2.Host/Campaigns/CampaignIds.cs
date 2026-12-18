using System.Security.Cryptography;

namespace IC2.Host.Campaigns;

public static class CampaignIds
{
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    public static string NewId()
    {
        var characters = new char[26];
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        for (var index = 9; index >= 0; index--)
        {
            characters[index] = Alphabet[(int)(timestamp & 31)];
            timestamp >>= 5;
        }

        var randomness = RandomNumberGenerator.GetBytes(10);
        var buffer = 0;
        var bits = 0;
        var position = 10;
        foreach (var value in randomness)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                characters[position++] = Alphabet[(buffer >> bits) & 31];
            }
        }

        return new string(characters);
    }
}
