using Android.Content;
using Codex.Domain.Charts;
using Java.Nio;
using Xamarin.TensorFlow.Lite;

namespace Score;

/// <summary>
/// Spotify's Basic Pitch on the phone, from <c>Assets/note-model.tflite</c>: two seconds of sound in, how surely each piano
/// key is sounding and being struck out. One at a time, and closed when the song is done.
/// </summary>
public sealed class TfLiteNoteModel : INoteModel, IDisposable
{
    public const string AssetName = "note-model.tflite";

    // The model's outputs, in its own order; the third, the bend of each note, isn't used.
    private const int Struck = 0;
    private const int Sounding = 1;
    private const int Bends = 2;
    private const int BendsInAKey = 3;

    private readonly Interpreter interpreter;
    private readonly ByteBuffer model;
    private readonly ByteBuffer input = Buffer(NoteFinder.WindowSamples);
    private readonly ByteBuffer struckOut = Buffer(NoteFinder.WindowFrames * NoteFinder.Keys);
    private readonly ByteBuffer soundingOut = Buffer(NoteFinder.WindowFrames * NoteFinder.Keys);
    private readonly ByteBuffer bendsOut = Buffer(NoteFinder.WindowFrames * NoteFinder.Keys * BendsInAKey);

    public TfLiteNoteModel(Context context)
    {
        using var asset = context.Assets!.Open(AssetName);
        using var bytes = new MemoryStream();
        asset.CopyTo(bytes);
        model = ByteBuffer.AllocateDirect((int)bytes.Length)!;
        model.Order(ByteOrder.NativeOrder()!);
        model.Put(bytes.ToArray());
        model.Rewind();
        interpreter = new Interpreter(model);
        interpreter.AllocateTensors();
    }

    public void Listen(float[] window, float[] sounding, float[] struck)
    {
        var bytes = new byte[window.Length * sizeof(float)];
        System.Buffer.BlockCopy(window, 0, bytes, 0, bytes.Length);
        input.Rewind();
        input.Put(bytes);
        foreach (var buffer in new[] { input, struckOut, soundingOut, bendsOut })
        {
            buffer.Rewind();
        }

        IDictionary<Java.Lang.Integer, Java.Lang.Object> outputs = new Dictionary<Java.Lang.Integer, Java.Lang.Object>
        {
            [Java.Lang.Integer.ValueOf(Struck)!] = struckOut,
            [Java.Lang.Integer.ValueOf(Sounding)!] = soundingOut,
            [Java.Lang.Integer.ValueOf(Bends)!] = bendsOut,
        };
        interpreter.RunForMultipleInputsOutputs([input], outputs);
        Read(soundingOut, sounding);
        Read(struckOut, struck);
    }

    public void Dispose()
    {
        interpreter.Close();
        interpreter.Dispose();
        model.Dispose();
        input.Dispose();
        struckOut.Dispose();
        soundingOut.Dispose();
        bendsOut.Dispose();
    }

    private static ByteBuffer Buffer(int floats)
    {
        var buffer = ByteBuffer.AllocateDirect(floats * sizeof(float))!;
        buffer.Order(ByteOrder.NativeOrder()!);
        return buffer;
    }

    private static void Read(ByteBuffer from, float[] into)
    {
        var bytes = new byte[into.Length * sizeof(float)];
        from.Rewind();
        from.Get(bytes);
        System.Buffer.BlockCopy(bytes, 0, into, 0, bytes.Length);
    }
}
