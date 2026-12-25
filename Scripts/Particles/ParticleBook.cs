using System.Collections.Generic;

namespace Goose2Client.Particles
{
    public sealed class ParticleBook<TKey> where TKey : notnull
    {
        public const long Persistent = -1;

        private readonly Dictionary<TKey, ulong> _expiresAt = new();

        public bool Set(TKey key, ulong nowMs, long remainingMs)
        {
            bool isNew = !_expiresAt.ContainsKey(key);
            _expiresAt[key] = Deadline(nowMs, remainingMs);
            return isNew;
        }

        public bool Remove(TKey key) => _expiresAt.Remove(key);

        public List<TKey> TakeExpired(ulong nowMs)
        {
            var expired = new List<TKey>();
            foreach (var entry in _expiresAt)
                if (entry.Value != ulong.MaxValue && entry.Value <= nowMs)
                    expired.Add(entry.Key);
            foreach (var key in expired)
                _expiresAt.Remove(key);
            return expired;
        }

        private static ulong Deadline(ulong nowMs, long remainingMs)
        {
            if (remainingMs < 0)
                return ulong.MaxValue;
            var ms = (ulong)remainingMs;
            return nowMs > ulong.MaxValue - ms ? ulong.MaxValue : nowMs + ms;
        }
    }
}
