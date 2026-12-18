using System.Security.Cryptography;

namespace IC2.Host.Campaigns;

public static class CampaignIds
{
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const int RandomnessLength = 10;

    private static readonly object Gate = new();
    private static readonly byte[] LastRandomness = new byte[RandomnessLength];
    private static long _lastTimestamp = -1;

    public static string NewId()
    {
        lock (Gate)
        {
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var randomness = RandomNumberGenerator.GetBytes(RandomnessLength);
            if (timestamp <= _lastTimestamp)
            {
                timestamp = _lastTimestamp;
                randomness = (byte[])LastRandomness.Clone();
                if (!Increment(randomness))
                {
                    timestamp++;
                    randomness = RandomNumberGenerator.GetBytes(RandomnessLength);
                }
            }

            _lastTimestamp = timestamp;
            Array.Copy(randomness, LastRandomness, RandomnessLength);
            return Format(timestamp, randomness);
        }
    }

    public static string Format(long timestampMilliseconds, byte[] randomness)
    {
        ArgumentNullException.ThrowIfNull(randomness);
        if (randomness.Length != RandomnessLength)
        {
            throw new ArgumentException($"The randomness must be {RandomnessLength} bytes.", nameof(randomness));
        }

        var characters = new char[26];
        var timestamp = timestampMilliseconds;
        for (var index = 9; index >= 0; index--)
        {
            characters[index] = Alphabet[(int)(timestamp & 31)];
            timestamp >>= 5;
        }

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

    private static bool Increment(byte[] bytes)
    {
        for (var index = bytes.Length - 1; index >= 0; index--)
        {
            if (++bytes[index] != 0)
            {
                return true;
            }
        }

        Array.Clear(bytes);
        return false;
    }
}
