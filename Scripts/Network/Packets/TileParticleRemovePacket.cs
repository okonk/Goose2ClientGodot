namespace Goose2Client.Network.Packets
{
    // Wire format: RPM<x>,<y>,<name> — tiles are 1-based on the wire, as with ZADD.
    public class TileParticleRemovePacket : PacketHandler
    {
        public int X { get; set; }
        public int Y { get; set; }
        public string Name { get; set; } = "";

        public override string Prefix { get; } = "RPM";

        public override object Parse(PacketParser p)
        {
            var packet = new TileParticleRemovePacket
            {
                X = p.GetInt32() - 1,
                Y = p.GetInt32() - 1,
                Name = p.GetString(),
            };
            return packet;
        }
    }
}
