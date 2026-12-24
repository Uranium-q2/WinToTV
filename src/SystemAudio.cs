using System;
using System.Runtime.InteropServices;

namespace WinToTV
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator { void _Enum(); void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device); }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice { void Activate([In] ref Guid iid, int context, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object result); }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        void Initialize(int mode, int flags, long duration, long period, [In] ref WaveFormat format, IntPtr session);
        void _GetBufferSize(); void _GetStreamLatency(); void _GetCurrentPadding(); void _IsFormatSupported(); void _GetMixFormat(); void _GetDevicePeriod();
        void Start();
        void Stop();
        void _Reset(); void _SetEventHandle();
        void GetService([In] ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        void GetBuffer(out IntPtr data, out int frames, out int flags, IntPtr position, IntPtr counter);
        void ReleaseBuffer(int frames);
        void GetNextPacketSize(out int frames);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct WaveFormat { public short Tag, Channels; public int Rate, ByteRate; public short BlockAlign, Bits, Extra; }

    /// <summary>Reads what the PC is playing as 48 kHz 16-bit stereo.</summary>
    sealed class SystemAudio : IDisposable
    {
        public const int Rate = 48000, FrameBytes = 4;
        readonly IAudioClient client;
        readonly IAudioCaptureClient capture;

        public SystemAudio()
        {
            IMMDevice device;
            ((IMMDeviceEnumerator)new DeviceEnumerator()).GetDefaultAudioEndpoint(0, 0, out device);
            Guid iid = typeof(IAudioClient).GUID;
            object o;
            device.Activate(ref iid, 23, IntPtr.Zero, out o);
            client = (IAudioClient)o;
            WaveFormat f = new WaveFormat { Tag = 1, Channels = 2, Rate = Rate, ByteRate = Rate * FrameBytes, BlockAlign = FrameBytes, Bits = 16 };
            // Loopback, with Windows converting from the device's own format.
            client.Initialize(0, unchecked((int)0x88020000), 5000000, 0, ref f, IntPtr.Zero);
            iid = typeof(IAudioCaptureClient).GUID;
            client.GetService(ref iid, out o);
            capture = (IAudioCaptureClient)o;
            client.Start();
        }

        /// <summary>Returns the next block, or null when nothing is waiting.</summary>
        public byte[] Read()
        {
            int frames, flags;
            capture.GetNextPacketSize(out frames);
            if (frames == 0) return null;
            IntPtr data;
            capture.GetBuffer(out data, out frames, out flags, IntPtr.Zero, IntPtr.Zero);
            byte[] block = new byte[frames * FrameBytes];
            if ((flags & 2) == 0) Marshal.Copy(data, block, 0, block.Length);
            capture.ReleaseBuffer(frames);
            return block;
        }

        public void Dispose()
        {
            try { client.Stop(); } catch (COMException) { }
            Marshal.ReleaseComObject(capture);
            Marshal.ReleaseComObject(client);
        }
    }
}
