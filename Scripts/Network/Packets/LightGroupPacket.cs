namespace Goose2Client.Network.Packets
{
    // Wire format: MLG<group>,<0|1> (server: P.LightGroup).
    public class LightGroupPacket : PacketHandler
    {
        public string Group { get; set; } = "";
        public bool On { get; set; }

        public override string Prefix { get; } = "MLG";

        public override object Parse(PacketParser p)
        {
            return new LightGroupPacket
            {
                Group = p.GetString(),
                On = p.GetInt32() != 0,
            };
        }
    }
}
