using System;
using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;

namespace WinToTV
{
    sealed class StreamOptions
    {
        public Rectangle Monitor;
        public int Width = 1920, Height = 1080, Fps = 30, Bitrate = 12000000;
        public bool Audio = true;
    }

    /// <summary>Captures the screen and sound, encodes them with Windows' own encoders and broadcasts the result.</summary>
    sealed class Streamer : IDisposable
    {
        readonly StreamOptions options;
        readonly Broadcaster broadcaster;
        readonly Stopwatch clock = new Stopwatch();
        readonly ManualResetEvent ready = new ManualResetEvent(false);
        IMFSinkWriter writer;
        int videoIndex, audioIndex;
        Thread videoThread, audioThread;
        volatile bool stop;
        volatile Exception error;

        public long Frames;
        public Exception Error { get { return error; } }
        public Broadcaster Output { get { return broadcaster; } }
        public TimeSpan Elapsed { get { return clock.Elapsed; } }

        public Streamer(StreamOptions options, IPAddress local, IPAddress tv)
        {
            this.options = options;
            broadcaster = new Broadcaster(local, tv, options.Audio);
        }

        public void Start()
        {
            videoThread = NewThread(VideoLoop);
            videoThread.Start();
            ready.WaitOne();
            if (error != null) { broadcaster.Dispose(); throw new InvalidOperationException("The video encoder did not start. " + error.Message, error); }
        }

        static Thread NewThread(ThreadStart body)
        {
            Thread t = new Thread(body);
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.MTA);
            t.Priority = ThreadPriority.AboveNormal;
            return t;
        }

        void Open()
        {
            MF.MFStartup(MF.Version, 0);
            IntPtr stream;
            MF.MFCreateMFByteStreamOnStream(broadcaster, out stream);
            IMFAttributes a;
            MF.MFCreateAttributes(out a, 4);
            MF.Set(a, MF.ContainerType, MF.ContainerMpeg2);
            MF.Set(a, MF.HardwareTransforms, 1);
            MF.Set(a, MF.DisableThrottling, 1);
            MF.Set(a, MF.LowLatency, 1);
            MF.MFCreateSinkWriterFromURL(null, stream, a, out writer);
            Marshal.Release(stream);

            Action<IMFAttributes> picture = delegate (IMFAttributes t)
            {
                MF.Set(t, MF.Interlace, 2);
                MF.Set(t, MF.FrameSize, options.Width, options.Height);
                MF.Set(t, MF.FrameRate, options.Fps, 1);
                MF.Set(t, MF.PixelAspect, 1, 1);
            };
            IntPtr target = MF.NewType(MF.Video, MF.H264, delegate (IMFAttributes t)
            {
                picture(t);
                MF.Set(t, MF.Bitrate, options.Bitrate);
                MF.Set(t, MF.Profile, 100);
                MF.Set(t, MF.KeyframeSpacing, options.Fps);
            });
            IntPtr input = MF.NewType(MF.Video, MF.RGB32, delegate (IMFAttributes t) { picture(t); MF.Set(t, MF.Stride, options.Width * 4); });
            writer.AddStream(target, out videoIndex);
            Marshal.Release(target);

            IntPtr pcm = IntPtr.Zero;
            if (options.Audio)
            {
                Action<IMFAttributes> sound = delegate (IMFAttributes t)
                {
                    MF.Set(t, MF.Channels, 2);
                    MF.Set(t, MF.SampleRate, SystemAudio.Rate);
                    MF.Set(t, MF.Bits, 16);
                };
                IntPtr aac = MF.NewType(MF.Audio, MF.AAC, delegate (IMFAttributes t) { sound(t); MF.Set(t, MF.ByteRate, 24000); });
                pcm = MF.NewType(MF.Audio, MF.PCM, delegate (IMFAttributes t)
                {
                    sound(t);
                    MF.Set(t, MF.ByteRate, SystemAudio.Rate * SystemAudio.FrameBytes);
                    MF.Set(t, MF.BlockAlign, SystemAudio.FrameBytes);
                });
                writer.AddStream(aac, out audioIndex);
                Marshal.Release(aac);
            }
            writer.SetInputMediaType(videoIndex, input, null);
            Marshal.Release(input);
            if (options.Audio) { writer.SetInputMediaType(audioIndex, pcm, null); Marshal.Release(pcm); }
            writer.BeginWriting();
        }

        void VideoLoop()
        {
            try
            {
                Open();
                clock.Start();
                if (options.Audio) { audioThread = NewThread(AudioLoop); audioThread.Start(); }
                ready.Set();
                using (ScreenCapture capture = new ScreenCapture(options.Monitor, options.Width, options.Height))
                {
                    long step = 10000000L / options.Fps, slot = 0;
                    while (!stop)
                    {
                        long wait = slot * step - clock.Elapsed.Ticks;
                        if (wait > 10000) { Thread.Sleep((int)(wait / 10000)); continue; }
                        // Skip slots that were missed while the PC was busy instead of falling behind.
                        slot = Math.Max(slot, clock.Elapsed.Ticks / step);
                        IMFMediaBuffer buffer;
                        MF.MFCreateMemoryBuffer(capture.ByteCount, out buffer);
                        IntPtr data; int max, current;
                        buffer.Lock(out data, out max, out current);
                        try { capture.Grab(data); } finally { buffer.Unlock(); }
                        buffer.SetCurrentLength(capture.ByteCount);
                        Write(videoIndex, buffer, slot * step, step);
                        Interlocked.Increment(ref Frames);
                        slot++;
                    }
                }
            }
            catch (Exception e) { error = e; stop = true; }
            finally
            {
                ready.Set();
                if (audioThread != null) audioThread.Join(3000);
                if (writer != null) { writer.DoFinalize(); Marshal.ReleaseComObject(writer); writer = null; }
            }
        }

        void Write(int index, IMFMediaBuffer buffer, long time, long duration)
        {
            IMFSample sample = MF.NewSample(buffer, time, duration);
            writer.WriteSample(index, sample);
            Marshal.ReleaseComObject(sample);
            Marshal.ReleaseComObject(buffer);
        }

        void AudioLoop()
        {
            SystemAudio audio = null;
            long written = 0, retryAt = 0;
            try
            {
                while (!stop)
                {
                    byte[] block = null;
                    try
                    {
                        if (audio == null && clock.ElapsedMilliseconds >= retryAt) audio = new SystemAudio();
                        if (audio != null) block = audio.Read();
                    }
                    catch (COMException)
                    {
                        // The output device was unplugged or changed: reopen the new default.
                        if (audio != null) { audio.Dispose(); audio = null; }
                        retryAt = clock.ElapsedMilliseconds + 1000;
                    }
                    if (block != null) { WriteAudio(block, ref written); continue; }
                    // Windows delivers nothing while the PC is silent, but the TV needs a continuous track.
                    long missing = clock.Elapsed.Ticks * SystemAudio.Rate / 10000000L - written;
                    if (missing > SystemAudio.Rate / 5)
                        WriteAudio(new byte[(missing - SystemAudio.Rate / 10) * SystemAudio.FrameBytes], ref written);
                    Thread.Sleep(5);
                }
            }
            catch (Exception e) { if (!stop) { error = e; stop = true; } }
            finally { if (audio != null) audio.Dispose(); }
        }

        void WriteAudio(byte[] block, ref long written)
        {
            int frames = block.Length / SystemAudio.FrameBytes;
            IMFMediaBuffer buffer;
            MF.MFCreateMemoryBuffer(block.Length, out buffer);
            IntPtr data; int max, current;
            buffer.Lock(out data, out max, out current);
            Marshal.Copy(block, 0, data, block.Length);
            buffer.Unlock();
            buffer.SetCurrentLength(block.Length);
            Write(audioIndex, buffer, written * 10000000L / SystemAudio.Rate, frames * 10000000L / SystemAudio.Rate);
            written += frames;
        }

        public void Dispose()
        {
            stop = true;
            if (videoThread != null) videoThread.Join(6000);
            broadcaster.Dispose();
        }
    }
}
