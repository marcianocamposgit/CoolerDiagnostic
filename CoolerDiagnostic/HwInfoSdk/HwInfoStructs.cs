// =============================================================
//  HwInfoSdk/HwInfoStructs.cs
//  Structs exatas do protocolo HWiNFO Shared Memory v2
//  Fonte: HWiNFO SDK oficial (hwinfo.com/forum/threads/hwinfo-sdk)
// =============================================================

using System.Runtime.InteropServices;

namespace CoolerDiagnostic.HwInfoSdk
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct HWiNFO_SHARED_MEM
    {
        public uint dwSignature;              // 'HWiS' = 0x53695748
        public uint dwVersion;
        public uint dwRevision;
        public long poll_time;                // último poll (FILETIME)
        public uint dwOffsetOfSensorSection;
        public uint dwSizeOfSensorElement;
        public uint dwNumSensorElements;
        public uint dwOffsetOfReadingSection;
        public uint dwSizeOfReadingElement;
        public uint dwNumReadingElements;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Ansi)]
    public struct HWiNFO_SENSOR
    {
        public uint dwSensorID;
        public uint dwSensorInst;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szSensorNameOrig;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szSensorNameUser;
    }

    public enum HWiNFO_READING_TYPE : uint
    {
        NONE = 0,
        TEMP = 1,
        VOLT = 2,
        FAN = 3,
        CURRENT = 4,
        POWER = 5,
        CLOCK = 6,
        USAGE = 7,
        OTHER = 8,
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Ansi)]
    public struct HWiNFO_READING
    {
        public HWiNFO_READING_TYPE tReading;
        public uint dwSensorIndex;
        public uint dwReadingID;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szLabelOrig;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szLabelUser;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 16)]
        public string szUnit;

        public double Value;
        public double ValueMin;
        public double ValueMax;
        public double ValueAvg;
    }
}
