using EdsDcfStudio.Core.Mapping;

namespace EdsDcfStudio.Core.Tests.Mapping;

public sealed class CanFrameTests
{
    [Theory]
    [InlineData("01 02 0A", null, "01 02 0A")]
    [InlineData("01020a", null, "01 02 0A")]
    [InlineData("0x01, 0x2, 0xFF", null, "01 02 FF")]
    [InlineData("7", null, "07")]
    [InlineData("181 01 02", 0x181u, "01 02")]
    [InlineData("a trace\n181#0102", 0x181u, "01 02")]
    [InlineData("181#0102", 0x181u, "01 02")]
    [InlineData("181#01.02", 0x181u, "01 02")]
    [InlineData("181#", 0x181u, "")]
    [InlineData("(1436509052.249713) vcan0 181#37020000 R", 0x181u, "37 02 00 00")]
    [InlineData("  can0  181   [8]  37 02 10 27 00 00 00 00   '7..'....'", 0x181u, "37 02 10 27 00 00 00 00")]
    [InlineData("     1)      1841.0  Rx         0181  3  37 02 10 ", 0x181u, "37 02 10")]
    [InlineData("     1)      1841.0 1  Rx        0181 -  3    37 02 10 ", 0x181u, "37 02 10")]
    [InlineData("      1      1059.900 DT     0181 Rx 2    37 02 ", 0x181u, "37 02")]
    [InlineData("      1      1059.900 DT 1      0181 Rx -  2    37 02 ", 0x181u, "37 02")]
    [InlineData("   0.0234 1  181             Rx   d 2 37 02  Length = 230000 BitCount = 119 ID = 385", 0x181u, "37 02")]
    [InlineData(";$FILEVERSION=1.1\n     1)      1841.0  Rx         0181  1  37\n     2)   1842.0  Rx         0182  1  38", 0x181u, "37")]
    public void A_frame_is_read_from_bytes_and_from_lines_of_traces(string text, uint? identifier, string bytes)
    {
        CanFrame.TryParse(text, out CanFrame? frame).Should().Be(CanFrameError.None);

        (frame!.Identifier, frame.IsExtended, CanFrame.Write(frame.Data)).Should().Be((identifier, false, bytes));
    }

    [Theory]
    [InlineData("00000181#01", 0x181u)]
    [InlineData("can0  18FF0181  [1]  01", 0x18FF0181u)]
    [InlineData("18FF0181 01", 0x18FF0181u)]
    [InlineData("0.1 1 181x Rx d 1 01", 0x181u)]
    [InlineData("1) 1.0 Rx 00000181 1 01", 0x181u)]
    public void An_identifier_of_29_bits_is_told_apart(string text, uint identifier)
    {
        CanFrame.TryParse(text, out CanFrame? frame).Should().Be(CanFrameError.None);

        (frame!.Identifier, frame.IsExtended).Should().Be((identifier, true));
    }

    [Theory]
    [InlineData(null, CanFrameError.Empty)]
    [InlineData("  \n ", CanFrameError.Empty)]
    [InlineData("hello", CanFrameError.Unreadable)]
    [InlineData("01 0G", CanFrameError.Unreadable)]
    [InlineData("12G 01", CanFrameError.Unreadable)]
    [InlineData("1234 01", CanFrameError.Unreadable)]
    [InlineData(", ;", CanFrameError.Unreadable)]
    [InlineData("can0 181 [\uFF12] 01 02", CanFrameError.Unreadable)]
    [InlineData("0.1 1 181 Rx d \uFF12 01 02", CanFrameError.Unreadable)]
    [InlineData("1) 1.0 Rx 0181 \uFF12 01 02", CanFrameError.Unreadable)]
    [InlineData("FFFFFFFF#01", CanFrameError.Unreadable)]
    [InlineData("01 02 03 04 05 06 07 08 09", CanFrameError.TooLong)]
    [InlineData("181##10102", CanFrameError.TooLong)]
    [InlineData("can0 181 [12] 01 02 03 04 05 06 07 08 09 0A 0B 0C", CanFrameError.TooLong)]
    [InlineData("01020", CanFrameError.Incomplete)]
    [InlineData("181#010", CanFrameError.Incomplete)]
    [InlineData("can0 181 [3] 01 02", CanFrameError.Incomplete)]
    [InlineData("a trace\n181#010\nhello", CanFrameError.Incomplete)]
    [InlineData("181#R", CanFrameError.Remote)]
    [InlineData("can0 181 [0] remote request", CanFrameError.Remote)]
    [InlineData("0.1 1 181 Rx r 8", CanFrameError.Remote)]
    public void Anything_else_is_refused_with_the_reason(string? text, CanFrameError error)
    {
        CanFrame.TryParse(text, out CanFrame? frame).Should().Be(error);

        frame.Should().BeNull();
    }
}
