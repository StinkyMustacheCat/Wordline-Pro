using System.Buffers.Binary;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Wordline.Desktop;
using Wordline.Editing;
using Wordline.Engine;

internal static class JoinChecks
{
    public static int Window(string work)
    {
        Program.Build(true).SetupWithoutStarting();
        var session = new EditingSession();
        var window = new MainWindow(session);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        int code = 1;
        window.Opened += async (_, _) =>
        {
            Window? inspector = null;
            try
            {
                await window.OpenPath(Path.GetFullPath(Path.Combine(work, "direct.wordline")));
                var view = window.GetVisualDescendants().OfType<WaveformView>().Single();
                view.SetSelection(null, .5);
                Task opening = window.OpenJoin();
                for (int i = 0; i < 160 && !opening.IsCompleted && inspector == null; i++)
                {
                    await Task.Delay(50);
                    inspector = window.OwnedWindows.FirstOrDefault(item => item.Title?.StartsWith("Smart Join") == true);
                }
                if (opening.IsFaulted) await opening;
                Check(inspector != null && inspector.IsVisible, "inspector visible con gráficos por software");
                var dialog = inspector!;
                var values = dialog.GetVisualDescendants().OfType<NumericUpDown>().ToArray();
                values.Single().Value = 10;
                var commands = dialog.GetVisualDescendants().OfType<Button>().ToArray();
                commands.Single(button => Equals(button.Content, "Oír ajuste actual")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(1200);
                Check(dialog.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text?.StartsWith("Escuchando fundido") == true),
                    "se puede escuchar una variación del empalme");
                using (var capture = new RenderTargetBitmap(new PixelSize((int)dialog.ClientSize.Width, (int)dialog.ClientSize.Height)))
                {
                    capture.Render(dialog);
                    capture.Save(Path.Combine(work, "inspector.png"));
                }
                commands.Single(button => Equals(button.Content, "Aplicar unión")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await opening.WaitAsync(TimeSpan.FromSeconds(2));
                Check(session.GetJoinPositions().Single() == .5 && session.Duration == 1, "aplicar desde Avalonia conserva el montaje");
                await window.SavePath(Path.GetFullPath(Path.Combine(work, "desde-avalonia.wordline")));
                code = 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); }
            finally { inspector?.Close(); stop.Cancel(); }
        };
        window.Show();
        Dispatcher.UIThread.MainLoop(stop.Token);
        return code;
    }

    public static void Run(string work)
    {
        string audio = Path.Combine(work, "join-original.wav");
        MakeSource(audio);
        string hash = AudioMedia.Hash(audio, CancellationToken.None);
        var session = new EditingSession();
        session.InsertAudio(EditingSession.PrepareImport(audio, CancellationToken.None), 0);
        session.CreateText(new AudioRange(1.62, 1.78), "conservar");
        var trim = new AudioRange(.5, 1.5);
        var draft = session.ProposeJoin(trim, 0, CancellationToken.None).GetAwaiter().GetResult();
        Check(draft.Before >= 480 && draft.After >= 480 && draft.Waves.Count == 2 && draft.Suggested != null,
            "Smart Join propone en un tramo de baja energía y dibuja ambos márgenes");
        Check(session.Duration == 2 && session.GetJoinPositions().Count == 0, "proponer no cambia el proyecto");

        string dry = Path.Combine(work, "direct.wordline");
        session.ApplySmartJoin(draft, null);
        session.Save(dry);
        short[] direct = Decode(Store.Load(dry), 0, 1);

        foreach (var side in new[] { JoinSide.Before, JoinSide.After })
        {
            session.Undo();
            Check(session.Duration == 2, "se deshace el corte anterior en un paso");
            draft = session.ProposeJoin(trim, 0, CancellationToken.None).GetAwaiter().GetResult();
            var settings = new JoinSetting(480, side, JoinCurve.Linear);
            session.ApplySmartJoin(draft, settings);
            Check(session.Duration == 1 && session.GetJoinPositions().Single() == .5, "el fundido no cambia la duración tras el corte " + side);
            var text = session.GetTranscript().words.Single();
            Check(text.start == 29760 && text.end == 37440 && !text.timing_uncertain, "el texto posterior se desplaza solo por el corte");

            string file = Path.Combine(work, "mixed-" + side + ".wordline");
            session.Save(file);
            var reopened = new EditingSession();
            reopened.Open(file);
            string wav = Path.Combine(work, "mixed-" + side + ".wav");
            reopened.ExportWaveAsync(wav, CancellationToken.None).GetAwaiter().GetResult();
            var saved = Store.Load(file);
            Check(JoinTransitions.Read(saved.Active).Single().samples == 480, "se reabre la unión con duración en muestras");
            short[] streamed = Decode(saved, 0, 1);
            short[] exported = ReadWav(wav);
            Check(streamed.SequenceEqual(exported), "reproducción y exportación WAV entregan el mismo PCM " + side);
            var local = JoinTransitions.Read(saved.Active).Single();
            int blendStart = local.side == JoinSide.Before ? 23520 : 24000;
            short[] middle = Decode(saved, (blendStart + 120) / 48000d, (blendStart + 360) / 48000d);
            Check(middle.Length == 240 && middle.SequenceEqual(streamed.Skip(blendStart + 120).Take(240)), "buscar dentro del fundido conserva la envolvente");
            Check(Math.Abs(direct[24000] - direct[23999]) > 800 &&
                Enumerable.Range(blendStart, 481).Max(i => Math.Abs(streamed[i] - streamed[i - 1])) < 30 &&
                direct.Take(blendStart - 1).SequenceEqual(streamed.Take(blendStart - 1)) &&
                direct.Skip(blendStart + 480).SequenceEqual(streamed.Skip(blendStart + 480)),
                "la amplitud cambia gradualmente solo dentro del fundido " + side);
        }

        session.Undo();
        session.CreateText(new AudioRange(.4, .7), "proteger");
        session.CreateText(new AudioRange(1.4, 1.6), "borde");
        draft = session.ProposeJoin(trim, 0, CancellationToken.None).GetAwaiter().GetResult();
        Check(draft.Suggested == null, "Smart Join se abstiene de proponer en zonas con texto");
        session.Cut(new AudioRange(.1, .2));
        bool rejected = false;
        try { session.ApplySmartJoin(draft, null); } catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "una propuesta vencida no modifica otro estado del proyecto");
        Check(AudioMedia.Hash(audio, CancellationToken.None) == hash, "el original permanece intacto");
    }

    private static void MakeSource(string file)
    {
        using var writer = new BinaryWriter(File.Create(file), Encoding.ASCII);
        const int samples = 96000;
        writer.Write("RIFF"u8.ToArray()); writer.Write(36 + samples * 2);
        writer.Write("WAVEfmt "u8.ToArray()); writer.Write(16); writer.Write((short)1); writer.Write((short)1);
        writer.Write(48000); writer.Write(96000); writer.Write((short)2); writer.Write((short)16);
        writer.Write("data"u8.ToArray()); writer.Write(samples * 2);
        for (int i = 0; i < samples; i++) writer.Write((short)(i < samples / 2 ? 820 : -820));
    }

    private static short[] Decode(Project project, double start, double end)
    {
        using var process = Tools.Start(Tools.FFmpeg, AudioRender.StreamArguments(project, start, end));
        var errors = process.StandardError.ReadToEndAsync();
        using var stream = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(stream);
        process.WaitForExit();
        if (process.ExitCode != 0) throw new IOException(errors.GetAwaiter().GetResult());
        byte[] bytes = stream.ToArray();
        return Enumerable.Range(0, bytes.Length / 4).Select(i => BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(i * 4, 2))).ToArray();
    }

    private static short[] ReadWav(string path)
    {
        using var input = new BinaryReader(File.OpenRead(path));
        input.BaseStream.Position = 12;
        for (; input.BaseStream.Position + 8 < input.BaseStream.Length;)
        {
            string id = Encoding.ASCII.GetString(input.ReadBytes(4));
            int length = input.ReadInt32();
            if (id == "data")
            {
                var samples = new short[length / 4];
                for (int i = 0; i < samples.Length; i++) { samples[i] = input.ReadInt16(); input.ReadInt16(); }
                return samples;
            }
            input.BaseStream.Position += length + (length & 1);
        }
        throw new InvalidDataException("No hay datos WAV.");
    }

    private static void Check(bool valid, string label)
    {
        if (!valid) throw new InvalidOperationException(label);
        Console.WriteLine("PASS " + label);
    }
}
