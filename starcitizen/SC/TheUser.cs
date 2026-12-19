using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace p4ktest.SC
{
    class TheUser
    {
        // game data cache (*.scj) outside the plugin folder, so a plugin update doesn't have to re-read Data.p4k
        public static string FileStoreDir = System.IO.Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "StarCitizenPlus", "cache") + "\\";
        public static bool UsePTU { get; set; } = false;
    }
}
