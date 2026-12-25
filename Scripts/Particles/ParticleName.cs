namespace Goose2Client.Particles
{
    public static class ParticleName
    {
        public static bool IsValid(string name)
        {
            if (string.IsNullOrEmpty(name))
                return false;

            foreach (var c in name)
                if (!IsAllowed(c))
                    return false;

            return !name.Contains("..");
        }

        private static bool IsAllowed(char c) =>
            (c >= 'a' && c <= 'z') ||
            (c >= 'A' && c <= 'Z') ||
            (c >= '0' && c <= '9') ||
            c is '-' or '_' or '.' or ':';
    }
}
