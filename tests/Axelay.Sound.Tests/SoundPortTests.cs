using System.Globalization;
using Axelay.Assets.Pack;

namespace Axelay.Sound.Tests;

/// <summary>
/// M7 step 2: SoundPort plays the game's side of the ports against the emulated chip from power-on, with the sound sets from the
/// committed base pack (no ROM).
/// </summary>
public class SoundPortTests
{
    private static SoundBank Bank() => Pack.Load(TestFiles.BasePack()).Sound()!;

    private record Row(string Kind, int Frame, string A, string B);

    /// <summary>
    /// The capture's run after its console reset (captures/sound-20261011, frames 338 on): from power-on the boot upload, then the
    /// four reloads at their frames and the logged commands pushed in the frame they were sent. At each upload's last byte the chip
    /// memory equals the captured image (3-7) in every byte any upload so far wrote, and the start address is $0200 (boot) or $3700.
    /// This includes the 128-166 bytes in $0204-$03C2 (inside the driver's code block) that the driver itself changes while it runs
    /// and that the pack alone cannot give (step 1's SoundPackTests leaves them out): the emulated driver changes them the same way.
    /// The sender sends exactly the logged commands in order.
    /// </summary>
    [SkippableFact]
    public void FromPowerOnTheUploadsGiveTheCapturedImages()
    {
        var rows = File.ReadAllLines(TestFiles.Capture(TestFiles.SoundStamp + ".csv")).Skip(1)
            .Select(l => l.Split(',')).Select(f => new Row(f[0], int.Parse(f[1], CultureInfo.InvariantCulture), f[3], f[4])).ToList();
        int reset = rows.FindIndex(r => r.Kind == "reset");
        rows = rows.Skip(reset + 1).ToList();
        int first = rows[0].Frame - 1, last = rows[^1].Frame;
        var bank = Bank();
        var port = new SoundPort(bank);

        var uploads = rows.Where(r => r.Kind == "upload").ToList();   // images 3-7
        var sets = new List<string> { bank.File.BootSet };
        sets.AddRange(rows.Where(r => r.Kind == "load").Select(r => "$01:" + r.A));
        Assert.Equal(5, uploads.Count);
        Assert.Equal(5, sets.Count);
        int done = 0;
        var written = new bool[0x10000];   // every byte any upload so far has written
        port.UploadFinished = start =>
        {
            var up = uploads[done];
            Assert.Equal(Convert.ToInt32(up.A, 16), start);
            var image = File.ReadAllBytes(TestFiles.Capture($"{TestFiles.SoundStamp}-{up.B}-spcram.bin"));
            bank.WriteSet(sets[done], new byte[0x10000], written);
            int count = 0, differ = 0;
            for (int a = 0; a < 0x10000; a++)
                if (written[a]) { count++; if (port.Chip.Ram[a] != image[a]) differ++; }
            Assert.True(differ == 0, $"image {up.B} ({sets[done]}): {differ} of {count} written bytes differ");
            done++;
        };

        port.Boot();
        Assert.Equal(0x0200, port.LastStartAddress);
        int load = 1;
        for (int frame = first; frame <= last; frame++)
        {
            foreach (var r in rows.Where(r => r.Frame == frame))
            {
                if (r.Kind == "load") { port.LoadSet(sets[load++]); Assert.Equal(0x3700, port.LastStartAddress); }
                else if (r.Kind == "cmd") port.Push(Convert.ToByte(r.A, 16));
            }
            port.Step();
        }
        Assert.Equal(5, done);
        var logged = rows.Where(r => r.Kind == "cmd").Select(r => Convert.ToByte(r.A, 16)).ToList();
        Assert.Equal(logged, port.Sent.Select(s => s.Command).ToList());
    }

    /// <summary>The sender after the title set is loaded: a command goes out on port 0, the driver echoes it, the next frame sends the
    /// next one; one command per frame however many are queued.</summary>
    [SkippableFact]
    public void TheDriverEchoesEachCommandAndTheNextGoesOutAFrameLater()
    {
        var bank = Bank();
        var port = new SoundPort(bank);
        port.Boot();
        for (int i = 0; i < 3; i++) port.Step();          // the original loads the title set 3 frames after the boot upload
        port.LoadSet("$01:8171");
        for (int i = 0; i < 10; i++) port.Step();          // let the driver start
        port.Push(0x67);
        port.Push(0x04);
        port.Step();
        Assert.Equal(new byte[] { 0x67 }, port.Sent.Select(s => s.Command).ToArray());
        Assert.Equal(0x67, port.Chip.PortOut[0]);           // echoed within the frame
        port.Step();
        Assert.Equal(new byte[] { 0x67, 0x04 }, port.Sent.Select(s => s.Command).ToArray());
        Assert.Equal(port.Sent[0].Step + 1, port.Sent[1].Step);
        Assert.Equal(0x04, port.Chip.PortOut[0]);
        port.Step();
        Assert.Equal(0, port.Queued);
    }

    /// <summary>Without an echo (the chip still in its boot ROM, which answers nothing but its own handshake) the command is written
    /// again every 4 frames and given up after 64; the next queued command goes out the frame after.</summary>
    [SkippableFact]
    public void WithoutAnEchoTheCommandIsResentEvery4FramesAndGivenUpAfter64()
    {
        var port = new SoundPort(Bank());
        port.Push(0x10);
        port.Push(0x11);
        var writes = new List<int>();
        for (int frame = 0; frame < 70; frame++)
        {
            port.Chip.PortIn[0] = 0xEE;                      // mark: a write by the sender this frame replaces it
            port.Step();
            if (port.Chip.PortIn[0] != 0xEE) writes.Add(frame);
        }
        // sent at frame 0; resent at waits 4, 8, ..., 60 (frames 4-60); wait 64 at frame 64 gives up; $11 goes out at frame 65 and
        // is resent at frame 69
        var expected = new List<int> { 0 };
        expected.AddRange(Enumerable.Range(1, 15).Select(k => 4 * k));
        expected.Add(65);
        expected.Add(69);
        Assert.Equal(expected, writes);
        Assert.Equal(new byte[] { 0x10, 0x11 }, port.Sent.Select(s => s.Command).ToArray());
        Assert.Equal(65, port.Sent[1].Step);
    }

    /// <summary>A deferred load blocks the sender until the idle loop runs it; afterwards the queue is empty.</summary>
    [SkippableFact]
    public void NothingIsSentWhileALoadIsPending()
    {
        var port = new SoundPort(Bank());
        port.Boot();
        for (int i = 0; i < 3; i++) port.Step();
        port.RequestLoad("$01:8171");
        port.Push(0x67);
        for (int i = 0; i < 5; i++) port.Step();
        Assert.Empty(port.Sent);
        Assert.True(port.LoadPending);
        Assert.True(port.RunDeferredLoad());
        Assert.False(port.LoadPending);
        Assert.Equal(0x3700, port.LastStartAddress);
        Assert.Equal(0, port.Queued);
        port.Step();
        Assert.Empty(port.Sent);
    }
}
