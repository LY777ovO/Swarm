using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace SwarmDesktop {
    // IFileOpenDialog inherits these slots from IFileDialog.
    static class FolderPicker {
        [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem {
            void BindToHandler();
            void GetParent();
            void GetDisplayName(uint kind,[MarshalAs(UnmanagedType.LPWStr)] out string path);
        }

        [ComImport,Guid("D57C7288-D4AD-4768-BE02-9D969532D960"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOpenDialog {
            [PreserveSig] int Show(IntPtr hwnd);
            void SetFileTypes();
            void SetFileTypeIndex();
            void GetFileTypeIndex();
            void Advise();
            void Unadvise();
            void SetOptions(uint options);
            void GetOptions(out uint options);
            void SetDefaultFolder(IShellItem folder);
            void SetFolder(IShellItem folder);
            void GetFolder();
            void GetCurrentSelection();
            void SetFileName();
            void GetFileName();
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)]string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)]string label);
            void SetFileNameLabel();
            void GetResult(out IShellItem item);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,out IShellItem item);

        internal static string Select(Window parent,string path){
            var dialog=(IFileOpenDialog)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")));
            IShellItem initial=null,result=null;
            try{
                uint flags;dialog.GetOptions(out flags);
                dialog.SetOptions(flags|0x20u|0x40u|0x800u);
                dialog.SetTitle("选择项目目录");
                dialog.SetOkButtonLabel("选择此文件夹");
                var iid=typeof(IShellItem).GUID;
                if(Directory.Exists(path) && SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out initial)==0)dialog.SetFolder(initial);
                int hr=dialog.Show(new WindowInteropHelper(parent).Handle);
                if(hr==unchecked((int)0x800704C7))return null;
                Marshal.ThrowExceptionForHR(hr);
                dialog.GetResult(out result);
                string picked;result.GetDisplayName(0x80058000u,out picked);
                return picked;
            }finally{
                if(result!=null)Marshal.ReleaseComObject(result);
                if(initial!=null)Marshal.ReleaseComObject(initial);
                Marshal.ReleaseComObject(dialog);
            }
        }
    }
}
