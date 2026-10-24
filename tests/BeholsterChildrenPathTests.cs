using System;
using System.Collections.Generic;

public sealed class BeholsterController { }

public sealed class AIActor
{
    public string EnemyGuid = "ordinary";
    public readonly HashSet<Type> Components = new HashSet<Type>();
    public T GetComponent<T>() where T : class, new()
    {
        return Components.Contains(typeof(T)) ? new T() : null;
    }
}

public partial class EtgMultiplayerPlugin
{
    private const int BeholsterChildTentacles = 6;
    private const string BeholsterChildPathRoot = "$etgm-beholster/";
    private const string BeholsterChildGuid = "4b992de5b4274168a8878ef9bf7ea36b";

    private static int checks;
    private static void Check(bool result, string name)
    {
        if (!result) throw new Exception("FAIL " + name);
        checks++;
    }

    public static int Main()
    {
        try { return Run(); }
        catch (Exception error) { Console.WriteLine(error.Message); return 1; }
    }

    private static int Run()
    {
        string guid = "4b992de5b4274168a8878ef9bf7ea36b";
        Check(!IsBeholsterChildActor(null), "null actor rejected");
        Check(!IsBeholsterChildActor(new AIActor()), "ordinary GUID rejected");
        Check(!IsBeholsterChildActor(new AIActor { EnemyGuid = "4b992de5b4274168a8878ef9bf7ea36e" }),
            "near-miss GUID rejected");
        AIActor missing = new AIActor { EnemyGuid = guid };
        Check(!IsBeholsterChildActor(missing), "missing controller rejected");
        AIActor normal = new AIActor { EnemyGuid = guid };
        normal.Components.Add(typeof(BeholsterController));
        Check(IsBeholsterChildActor(normal), "normal Beholster admitted");
        AIActor glitch = new AIActor { EnemyGuid = "6f1a0e4a2d7c4c0f9b3a5e8d2c1b7a90" };
        glitch.Components.Add(typeof(BeholsterController));
        Check(!IsBeholsterChildActor(glitch), "non-normal GUID rejected");

        List<string> paths = new List<string>();
        paths.Add(BeholsterChildPath(0, 0));
        paths.Add(BeholsterChildPath(1, 0));
        for (int i = 0; i < 6; i++)
        {
            paths.Add(BeholsterChildPath(2, i));
            paths.Add(BeholsterChildPath(3, i));
        }
        Check(paths.Count == 14, "fourteen paths");
        HashSet<string> unique = new HashSet<string>();
        for (int i = 0; i < paths.Count; i++)
        {
            Check(!string.IsNullOrEmpty(paths[i]), "path non-empty " + i);
            Check(paths[i].StartsWith(BeholsterChildPathRoot), "path prefix " + i);
            Check(paths[i].IndexOf('#') < 0, "path has no wire ordinal " + i);
            Check(unique.Add(paths[i]), "path unique " + i);
        }
        Check(BeholsterChildPath(0, 0) == "$etgm-beholster/eye/", "eye path");
        Check(BeholsterChildPath(1, 0) == "$etgm-beholster/pupil/", "pupil path");
        Check(BeholsterChildPath(2, 5) == "$etgm-beholster/tentacle/5/body/", "last body path");
        Check(BeholsterChildPath(3, 0) == "$etgm-beholster/tentacle/0/gun/", "first gun path");
        Check(BeholsterChildPath(2, -1) == "", "negative index rejected");
        Check(BeholsterChildPath(3, 6) == "", "index six rejected");
        Check(BeholsterChildPath(2, 99) == "", "index ninety-nine rejected");
        Check(BeholsterChildPath(9, 0) == "", "unknown kind rejected");
        Console.WriteLine("BEHOLSTER_CHILDREN PATH PASS checks=" + checks);
        return 0;
    }
}
