using System;
using System.Runtime.InteropServices;

namespace WinToTV
{
    [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFAttributes
    {
        void _GetItem(); void _GetItemType(); void _CompareItem(); void _Compare();
        void GetUINT32([In] ref Guid key, out int value);
        void GetUINT64([In] ref Guid key, out long value);
        void _GetDouble();
        void GetGUID([In] ref Guid key, out Guid value);
        void _GetStringLength(); void _GetString(); void _GetAllocatedString(); void _GetBlobSize(); void _GetBlob();
        void _GetAllocatedBlob(); void _GetUnknown(); void _SetItem(); void _DeleteItem(); void _DeleteAllItems();
        void SetUINT32([In] ref Guid key, int value);
        void SetUINT64([In] ref Guid key, long value);
        void _SetDouble();
        void SetGUID([In] ref Guid key, [In] ref Guid value);
    }

    [ComImport, Guid("045FA593-8799-42b8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaBuffer
    {
        void Lock(out IntPtr data, out int max, out int current);
        void Unlock();
        void GetCurrentLength(out int length);
        void SetCurrentLength(int length);
        void GetMaxLength(out int length);
    }

    [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSample
    {
        void _a0(); void _a1(); void _a2(); void _a3(); void _a4(); void _a5(); void _a6(); void _a7(); void _a8(); void _a9();
        void _b0(); void _b1(); void _b2(); void _b3(); void _b4(); void _b5(); void _b6(); void _b7(); void _b8(); void _b9();
        void _c0(); void _c1(); void _c2(); void _c3(); void _c4(); void _c5(); void _c6(); void _c7(); void _c8(); void _c9();
        void _GetSampleFlags(); void _SetSampleFlags();
        void GetSampleTime(out long time);
        void SetSampleTime(long time);
        void GetSampleDuration(out long duration);
        void SetSampleDuration(long duration);
        void GetBufferCount(out int count);
        void GetBufferByIndex(int index, out IMFMediaBuffer buffer);
        void ConvertToContiguousBuffer(out IMFMediaBuffer buffer);
        void AddBuffer(IMFMediaBuffer buffer);
    }

    [ComImport, Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSinkWriter
    {
        void AddStream(IntPtr targetType, out int index);
        void SetInputMediaType(int index, IntPtr inputType, IMFAttributes encodingParameters);
        void BeginWriting();
        void WriteSample(int index, IMFSample sample);
        void _SendStreamTick(); void _PlaceMarker();
        void NotifyEndOfSegment(int index);
        void _Flush();
        [PreserveSig] int DoFinalize();
    }

    static class MF
    {
        [DllImport("mfplat.dll", PreserveSig = false)] public static extern void MFStartup(int version, int flags);
        [DllImport("mfplat.dll", PreserveSig = false)] public static extern void MFCreateAttributes(out IMFAttributes attributes, int size);
        [DllImport("mfplat.dll", PreserveSig = false)] public static extern void MFCreateMediaType(out IntPtr type);
        [DllImport("mfplat.dll", PreserveSig = false)] public static extern void MFCreateSample(out IMFSample sample);
        [DllImport("mfplat.dll", PreserveSig = false)] public static extern void MFCreateMemoryBuffer(int size, out IMFMediaBuffer buffer);
        [DllImport("mfplat.dll", PreserveSig = false)]
        public static extern void MFCreateMFByteStreamOnStream(System.Runtime.InteropServices.ComTypes.IStream stream, out IntPtr byteStream);
        [DllImport("mfreadwrite.dll", PreserveSig = false, CharSet = CharSet.Unicode)]
        public static extern void MFCreateSinkWriterFromURL(string url, IntPtr byteStream, IMFAttributes attributes, out IMFSinkWriter writer);

        public const int Version = 0x00020070;
        const string Tail = "-0000-0010-8000-00AA00389B71";
        public static readonly Guid Video = new Guid("73646976" + Tail), Audio = new Guid("73647561" + Tail);
        public static readonly Guid H264 = new Guid("34363248" + Tail), RGB32 = new Guid("00000016" + Tail);
        public static readonly Guid AAC = new Guid("00001610" + Tail), PCM = new Guid("00000001" + Tail);
        public static readonly Guid ContainerMpeg2 = new Guid("bfc2dbf9-7bb4-4f8f-afde-e112c44ba882");
        public static readonly Guid ContainerType = new Guid("150ff23f-4abc-478b-ac4f-e1916fba1cca");
        public static readonly Guid HardwareTransforms = new Guid("a634a91c-822b-41b9-a494-4de4643612b0");
        public static readonly Guid DisableThrottling = new Guid("08b845d8-2b74-4afe-9d53-be16d2d5ae4f");
        public static readonly Guid LowLatency = new Guid("9c27891a-ed7a-40e1-88e8-b22727a024ee");
        public static readonly Guid MajorType = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        public static readonly Guid Subtype = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        public static readonly Guid Bitrate = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
        public static readonly Guid Interlace = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
        public static readonly Guid FrameSize = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
        public static readonly Guid FrameRate = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
        public static readonly Guid PixelAspect = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
        public static readonly Guid Stride = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
        public static readonly Guid Profile = new Guid("ad76a80b-2d5c-4e0b-b375-64e520137036");
        public static readonly Guid KeyframeSpacing = new Guid("c16eb52b-73a1-476f-8d62-839d6a020652");
        public static readonly Guid Channels = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
        public static readonly Guid SampleRate = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
        public static readonly Guid ByteRate = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731");
        public static readonly Guid BlockAlign = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d");
        public static readonly Guid Bits = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");

        public static void Set(IMFAttributes a, Guid key, int value) { a.SetUINT32(ref key, value); }
        public static void Set(IMFAttributes a, Guid key, Guid value) { a.SetGUID(ref key, ref value); }
        public static void Set(IMFAttributes a, Guid key, int high, int low) { a.SetUINT64(ref key, ((long)high << 32) | (uint)low); }

        public static IntPtr NewType(Guid major, Guid subtype, Action<IMFAttributes> fill)
        {
            IntPtr p;
            MFCreateMediaType(out p);
            IMFAttributes a = (IMFAttributes)Marshal.GetObjectForIUnknown(p);
            Set(a, MajorType, major);
            Set(a, Subtype, subtype);
            fill(a);
            return p;
        }

        public static IMFSample NewSample(IMFMediaBuffer buffer, long time, long duration)
        {
            IMFSample s;
            MFCreateSample(out s);
            s.AddBuffer(buffer);
            s.SetSampleTime(time);
            s.SetSampleDuration(duration);
            return s;
        }
    }
}
