using System.Runtime.InteropServices;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Services;

/// <summary>
/// Native Win32 open-file dialog via comdlg32.dll.
/// Works reliably when running elevated as Administrator (where WinRT FileOpenPicker is blocked).
/// </summary>
internal static class NativeFileDialog
{
    private const int OfnFileMustExist = 0x00001000;
    private const int OfnPathMustExist = 0x00000800;
    private const int OfnExplorer = 0x00080000;
    private const int OfnNoChangeDir = 0x00000008;

    public static string? ShowOpenWindowsImageDialog(nint ownerHwnd)
    {
        var fileBuffer = new string('\0', 1024);
        var ofn = new OpenFileName
        {
            StructSize = Marshal.SizeOf<OpenFileName>(),
            Owner = ownerHwnd,
            Filter = "Ảnh cài đặt Windows (*.iso;*.wim;*.esd)\0*.iso;*.wim;*.esd\0Tệp ISO (*.iso)\0*.iso\0Tệp WIM / ESD (*.wim;*.esd)\0*.wim;*.esd\0Tất cả tệp (*.*)\0*.*\0\0",
            FilterIndex = 1,
            File = fileBuffer,
            MaxFile = fileBuffer.Length,
            InitialDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory,
            Title = "Chọn tệp ảnh cài đặt Windows (.iso, .wim, .esd)",
            Flags = OfnExplorer | OfnFileMustExist | OfnPathMustExist | OfnNoChangeDir,
        };

        return GetOpenFileName(ref ofn) ? ofn.File.TrimEnd('\0') : null;
    }

    public static string? ShowSelectFolderDialog(nint ownerHwnd, string title = "Chọn thư mục lưu tệp ISO")
    {
        var dialog = (IFileOpenDialog)new FileOpenDialogClass();
        try
        {
            dialog.GetOptions(out var options);
            dialog.SetOptions(options | FosPickFolders | FosForceFileSystem | FosPathMustExist);
            dialog.SetTitle(title);

            var hr = dialog.Show(ownerHwnd);
            if (hr != 0)
            {
                return null;
            }

            dialog.GetResult(out var item);
            item.GetDisplayName(SigdnFileSysPath, out var path);
            return path;
        }
        finally
        {
            Marshal.ReleaseComObject(dialog);
        }
    }

    private const uint FosPickFolders = 0x00000020;
    private const uint FosForceFileSystem = 0x00000040;
    private const uint FosPathMustExist = 0x00000800;
    private const uint SigdnFileSysPath = 0x80058000;

    [DllImport("comdlg32.dll", EntryPoint = "GetOpenFileNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetOpenFileName(ref OpenFileName ofn);

    [ComImport]
    [Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
    private class FileOpenDialogClass;

    [ComImport]
    [Guid("42F85136-DB7E-439C-85F1-E4075D135FC8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOpenDialog
    {
        [PreserveSig]
        int Show(nint parent);
        void SetFileTypes(uint cFileTypes, nint rgFilterSpec);
        void SetFileTypeIndex(uint iFileType);
        void GetFileTypeIndex(out uint piFileType);
        void Advise(nint pfde, out uint pdwCookie);
        void Unadvise(uint dwCookie);
        void SetOptions(uint fos);
        void GetOptions(out uint pfos);
        void SetDefaultFolder(IShellItem psi);
        void SetFolder(IShellItem psi);
        void GetFolder(out IShellItem ppsi);
        void GetCurrentSelection(out IShellItem ppsi);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string pszName);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string pszTitle);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string pszText);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string pszLabel);
        void GetResult(out IShellItem ppsi);
        void AddPlace(IShellItem psi, int alignment);
        void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string pszDefaultExtension);
        void Close(int hr);
        void SetClientGuid(ref Guid guid);
        void ClearClientData();
        void SetFilter(nint pFilter);
    }

    [ComImport]
    [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(nint pbc, ref Guid bhid, ref Guid riid, out nint ppv);
        void GetParent(out IShellItem ppsi);
        void GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
        void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
        void Compare(IShellItem psi, uint hint, out int piOrder);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OpenFileName
    {
        public int StructSize;
        public nint Owner;
        public nint Instance;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string Filter;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? CustomFilter;
        public int MaxCustomFilter;
        public int FilterIndex;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string File;
        public int MaxFile;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? FileTitle;
        public int MaxFileTitle;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? InitialDir;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? Title;
        public int Flags;
        public short FileOffset;
        public short FileExtension;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? DefExt;
        public nint CustData;
        public nint Hook;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? TemplateName;
        public nint ReservedPtr;
        public int ReservedInt;
        public int FlagsEx;
    }
}
