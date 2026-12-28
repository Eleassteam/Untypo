using Untypo.Desktop;

internal static class StorageChangeTests
{
    internal static void Run(Action<string,bool> check)
    {
        var folder=Directory.CreateTempSubdirectory("untypo-clean-");
        try
        {
            var disk=new Recovery(folder.FullName);
            var clips=new Scratchbook(30);
            clips.Remember("old clip");
            clips.Remember("kept clip");
            var on=new Preferences { SaveDraft=true, SavePockets=true };
            var off=new Preferences();
            string draft=Path.Combine(folder.FullName,"draft.bin");
            string clip=Path.Combine(folder.FullName,"clip0.bin");
            string other=Path.Combine(folder.FullName,"clip1.bin");
            if (!disk.Save(on,"saved",clips)) throw new IOException("cannot prepare saved records");
            using (File.Open(draft,FileMode.Open,FileAccess.Read,FileShare.None))
            using (File.Open(clip,FileMode.Open,FileAccess.Read,FileShare.None))
            {
                var result=disk.ApplySettings(on,off,"",clips);
                check("report both locked records and still remove unlocked copies",
                    !result.Draft && !result.Pockets && !File.Exists(other));
            }
            check("retry failed removal on saving disabled settings",disk.ApplySettings(off,off,"",clips)==(true,true)
                && !File.Exists(draft) && !File.Exists(clip));

            if (!disk.Save(on,"saved",clips)) throw new IOException("cannot prepare stale records");
            var restarted=new Recovery(folder.FullName);
            var clear=new Preferences { ClearStored=true };
            check("ordinary unchanged settings leave storage alone",restarted.ApplySettings(off,off,"",clips)==(true,true)
                && File.Exists(draft) && File.Exists(clip));
            using (File.Open(draft+".tmp",FileMode.Create,FileAccess.ReadWrite,FileShare.None))
            {
                var result=restarted.ApplySettings(off,clear,"",clips);
                check("explicit clear after restart handles a locked temporary file independently",
                    !result.Draft && result.Pockets && !File.Exists(draft) && !File.Exists(clip));
            }
            check("another clear after unlock removes the temporary copy",
                restarted.ApplySettings(off,clear,"",clips)==(true,true) && !folder.EnumerateFiles().Any());

            var keepDraft=new Preferences { ClearStored=true,SaveDraft=true };
            check("re-enabling storage before save respects the final chosen flags",
                disk.Save(on,"old",clips) && disk.ApplySettings(on,keepDraft,"",clips)==(true,true)
                && disk.Load(keepDraft,new Scratchbook(30),out var restored) && restored=="old" && !File.Exists(clip));
        }
        finally { folder.Delete(true); }
    }
}
