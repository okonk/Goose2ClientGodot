using Goose2Client.Network;
using Goose2Client.Network.Packets;
using Xunit;

namespace Goose2Client.Network.Packets.Tests
{
    public class MapObjectPacketTests
    {
        // graphicId, graphicFile, soundId, soundFile, tileX, tileY, title, name, surname,
        // stack, material, flags, dropAnimation, then the tint
        private static string DoBBody(string tint)
        {
            return "10,0,0,0,5,6,,Sword,,1,0,0,0," + tint;
        }

        [Fact]
        public void DoB_StarTint_reads_the_trailing_name_parts()
        {
            var p = (MapObjectPacket)new MapObjectPacket().Parse(new PacketParser("DOB" + DoBBody("*") + ",FFA21A,,7", "DOB"));

            Assert.Equal(0, p.GraphicA);
            Assert.Equal("FFA21A", p.TitleColor);
            Assert.Null(p.SurnameColor);
            Assert.Equal(7, p.EnchantLevel);
        }

        [Fact]
        public void DoB_FourIntTint_reads_the_trailing_name_parts()
        {
            var p = (MapObjectPacket)new MapObjectPacket().Parse(new PacketParser("DOB" + DoBBody("255,10,20,30") + ",FFA21A,,7", "DOB"));

            Assert.Equal(30, p.GraphicA);
            Assert.Equal("FFA21A", p.TitleColor);
            Assert.Null(p.SurnameColor);
            Assert.Equal(7, p.EnchantLevel);
        }

        [Fact]
        public void DoB_reads_the_trailing_glow_colour()
        {
            var p = (MapObjectPacket)new MapObjectPacket().Parse(new PacketParser("DOB" + DoBBody("*") + ",4AA3FF,FFA21A,7,FFA21A", "DOB"));

            Assert.Equal("FFA21A", p.GlowColor);
            Assert.Equal(7, p.EnchantLevel);
        }

        [Fact]
        public void DoB_without_a_glow_colour_leaves_it_null()
        {
            var p = (MapObjectPacket)new MapObjectPacket().Parse(new PacketParser("DOB" + DoBBody("*") + ",FFA21A,,7", "DOB"));

            Assert.Null(p.GlowColor);
        }

        [Fact]
        public void DoB_WithoutATail_still_parses()
        {
            var p = (MapObjectPacket)new MapObjectPacket().Parse(new PacketParser("DOB" + DoBBody("*"), "DOB"));

            Assert.Equal("Sword", p.Name);
            Assert.Null(p.TitleColor);
            Assert.Null(p.SurnameColor);
            Assert.Equal(0, p.EnchantLevel);
        }

        [Fact]
        public void DoB_TailTruncatedAfterTitleColor_still_parses()
        {
            var p = (MapObjectPacket)new MapObjectPacket().Parse(new PacketParser("DOB" + DoBBody("*") + ",FFA21A", "DOB"));

            Assert.Equal("FFA21A", p.TitleColor);
            Assert.Null(p.SurnameColor);
            Assert.Equal(0, p.EnchantLevel);
        }

        // A trailing comma closes the title-colour token, it does not open an empty one
        [Fact]
        public void DoB_TailTruncatedAfterTitleColor_with_a_trailing_comma_still_parses()
        {
            var p = (MapObjectPacket)new MapObjectPacket().Parse(new PacketParser("DOB" + DoBBody("*") + ",FFA21A,", "DOB"));

            Assert.Equal("FFA21A", p.TitleColor);
            Assert.Null(p.SurnameColor);
            Assert.Equal(0, p.EnchantLevel);
        }
    }
}
