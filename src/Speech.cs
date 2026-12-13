using NAudio.CoreAudioApi;
using NAudio.Wave;
using SherpaOnnx;
using System.Collections.Concurrent;
using System.Buffers.Binary;

namespace Shengyu;

internal sealed record Source(string Id, string Name)
{
    public override string ToString() => Name;
    public static List<Source> List()
    {
        var result = new List<Source> {new("", "跟随系统默认设备")};
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            foreach (var d in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
                using (d) result.Add(new(d.ID,d.FriendlyName));
        }
        catch (Exception e) { Preferences.Log(e); }
        return result;
    }
    public static MMDevice Open(string id)
    {
        using var e = new MMDeviceEnumerator();
        return id.Length == 0 ? e.GetDefaultAudioEndpoint(DataFlow.Capture,Role.Multimedia) : e.GetDevice(id);
    }
}

internal sealed class Speech : IDisposable
{
    readonly OnlineRecognizer recognizer;
    const int Rate = 16000;
    public Speech()
    {
        var m = Path.Combine(AppContext.BaseDirectory, "model");
        string FileOf(string file, long size)
        {
            var path = Path.Combine(m,file);
            if (!File.Exists(path) || new FileInfo(path).Length != size) throw new InvalidDataException(file);
            // The sherpa C# binding marshals its file names as LPStr. Keep all
            // native arguments ASCII even when the installation path is Chinese.
            return Path.Combine("model",file);
        }
        var cfg = new OnlineRecognizerConfig();
        cfg.FeatConfig.SampleRate = Rate;
        cfg.FeatConfig.FeatureDim = 80;
        cfg.ModelConfig.Transducer.Encoder = FileOf("encoder.int8.onnx",155278641);
        cfg.ModelConfig.Transducer.Decoder = FileOf("decoder.onnx",11309084);
        cfg.ModelConfig.Transducer.Joiner = FileOf("joiner.int8.onnx",2581422);
        cfg.ModelConfig.Tokens = FileOf("tokens.txt",58806);
        cfg.ModelConfig.NumThreads = 2;
        cfg.ModelConfig.Provider = "cpu";
        cfg.DecodingMethod = "greedy_search";
        cfg.EnableEndpoint = 0;
        string previous = Environment.CurrentDirectory;
        try
        {
            Directory.SetCurrentDirectory(AppContext.BaseDirectory);
            recognizer = new OnlineRecognizer(cfg);
        }
        finally { Directory.SetCurrentDirectory(previous); }
        using var warmup = recognizer.CreateStream();
        if (warmup.Handle==IntPtr.Zero)
        {
            recognizer.Dispose();
            throw new InvalidDataException("Cannot create the recognition stream.");
        }
        warmup.AcceptWaveform(Rate,new float[8000]);
        while (recognizer.IsReady(warmup)) recognizer.Decode(warmup);
        _ = recognizer.GetResult(warmup).Text;
    }

    // A single owner feeds a stream in order. The callback receives only append-safe text.
    public void Decode(IEnumerable<float[]> frames, Preferences p, Action<string> emit, CancellationToken cancel,
        Action<string>? original=null)
    {
        Lexicon.Parse(p.Rules,out var lex);
        using var stream = recognizer.CreateStream();
        string seen = "", sent = "";
        int samples = 0;
        bool audible = false;
        void Update(bool end)
        {
            var raw = recognizer.GetResult(stream).Text;
            if (!end && raw == seen) return;
            seen = raw;
            if(end) original?.Invoke(Lexicon.Clean(raw));
            var text = lex.Format(raw,p.Punctuation,end,p.TechNames);
            if (!text.StartsWith(sent,StringComparison.Ordinal)) return;
            if (text.Length > sent.Length && !cancel.IsCancellationRequested)
            {
                emit(text[sent.Length..]);
                sent = text;
            }
        }
        foreach (var frame in frames)
        {
            cancel.ThrowIfCancellationRequested();
            samples += frame.Length;
            if (!audible) audible = frame.Any(x => Math.Abs(x) > 0.003f);
            stream.AcceptWaveform(Rate,frame);
            while (recognizer.IsReady(stream))
            {
                recognizer.Decode(stream);
                if (audible) Update(false);
            }
        }
        if (!audible || samples < 1600) return;
        stream.AcceptWaveform(Rate,new float[24000]);
        stream.InputFinished();
        while (recognizer.IsReady(stream)) recognizer.Decode(stream);
        Update(true);
    }
    public void Dispose() => recognizer.Dispose();
}

internal sealed class Capture
{
    readonly CancellationTokenSource abort = new();
    readonly TaskCompletionSource stop = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public volatile float Level;
    public string? TestOriginal { get; private set; }
    internal int ReceivedSamples {get;private set;}
    public bool Cancelled => abort.IsCancellationRequested;
    public void Stop() => stop.TrySetResult();
    public void Cancel() {abort.Cancel(); Stop();}

    public async Task Run(Speech speech, Preferences p, Action<string> emit, bool preview=false)
    {
        using var samples = new BlockingCollection<float[]>(240);
        using var device = Source.Open(p.Device);
        using var mic = new WasapiCapture(device,true,40) { WaveFormat = new WaveFormat(16000,16,1) };
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        mic.DataAvailable += (_,e) =>
        {
            if (e.BytesRecorded == 0 || Cancelled) return;
            var frame = new float[e.BytesRecorded / 2];
            ReceivedSamples += frame.Length;
            double sum = 0;
            for (int i=0; i<frame.Length; ++i)
            {
                var x = BinaryPrimitives.ReadInt16LittleEndian(e.Buffer.AsSpan(2*i,2))/32768f;
                frame[i] = x;
                sum += x*x;
            }
            Level = Math.Clamp((float)((20*Math.Log10(Math.Sqrt(sum/frame.Length)+1e-7)+57)/48),0,1);
            if (!samples.TryAdd(frame)) throw new IOException("capture overflow");
        };
        mic.RecordingStopped += (_,e) =>
        {
            samples.CompleteAdding();
            if (e.Exception is not null) ended.TrySetException(e.Exception);
            else ended.TrySetResult();
        };
        mic.StartRecording();
        Action<string>? keepOriginal=preview ? raw=>TestOriginal=raw : null;
        var decode = Task.Run(() => speech.Decode(samples.GetConsumingEnumerable(abort.Token),p,emit,abort.Token,keepOriginal));
        var first = await Task.WhenAny(stop.Task,ended.Task,decode).ConfigureAwait(false);
        mic.StopRecording();
        try { await ended.Task.ConfigureAwait(false); }
        finally { await decode.ConfigureAwait(false); }
        if (first != stop.Task && !stop.Task.IsCompleted) throw new IOException("capture interrupted");
    }
}
