namespace Goose2Client.Network.Packets
{
    // Wire format: RPC<x>,<y>,<name>,<remainingMs> — tiles are 1-based on the wire, as with ZADD.
    public class TileParticleAddPacket : PacketHandler
    {
        public int X { get; set; }
        public int Y { get; set; }
        public string Name { get; set; } = "";
        public long RemainingMs { get; set; }

        public override string Prefix { get; } = "RPC";

        public override object Parse(PacketParser p)
        {
            var packet = new TileParticleAddPacket
            {
                X = p.GetInt32() - 1,
                Y = p.GetInt32() - 1,
                Name = p.GetString(),
                RemainingMs = p.GetInt64(),
            };
            return packet;
        }
    }
}
