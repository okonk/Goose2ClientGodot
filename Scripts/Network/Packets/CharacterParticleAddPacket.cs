namespace Goose2Client.Network.Packets
{
    // Wire format: APC<loginId>,<name>,<remainingMs> — remainingMs is -1 for a persistent particle.
    public class CharacterParticleAddPacket : PacketHandler
    {
        public int LoginId { get; set; }
        public string Name { get; set; } = "";
        public long RemainingMs { get; set; }

        public override string Prefix { get; } = "APC";

        public override object Parse(PacketParser p)
        {
            var packet = new CharacterParticleAddPacket
            {
                LoginId = p.GetInt32(),
                Name = p.GetString(),
                RemainingMs = p.GetInt64(),
            };
            return packet;
        }
    }
}
