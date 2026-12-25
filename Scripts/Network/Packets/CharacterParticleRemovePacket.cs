namespace Goose2Client.Network.Packets
{
    public class CharacterParticleRemovePacket : PacketHandler
    {
        public int LoginId { get; set; }
        public string Name { get; set; } = "";

        public override string Prefix { get; } = "APM";

        public override object Parse(PacketParser p)
        {
            var packet = new CharacterParticleRemovePacket
            {
                LoginId = p.GetInt32(),
                Name = p.GetString(),
            };
            return packet;
        }
    }
}
