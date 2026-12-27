using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

// Explicit local integration check: opaque backup only, never calls Apply.
class SaveBackupProbe {
    static int Main() {
        try {
            var assembly=Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"EmeraldForge-next.exe"));
            var type=assembly.GetType("ForgeItemCreation");
            var roots=(IEnumerable<string>)type.GetMethod("SaveRoots",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
            var backup=(string)type.GetMethod("BackupSaves",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"backups","backup-fix-validation"),roots});
            Console.WriteLine("Backup verified: "+backup);
            Console.WriteLine("Character files: "+Directory.GetFiles(backup,"*.dat",SearchOption.AllDirectories).Length);
            Console.WriteLine("Runtime logs: "+Directory.GetFiles(backup,"*.log",SearchOption.AllDirectories).Length);
            return 0;
        }catch(Exception e){Console.WriteLine(e.InnerException==null?e.Message:e.InnerException.Message);return 1;}
    }
}
