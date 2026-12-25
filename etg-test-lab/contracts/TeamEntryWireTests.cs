using System;
using EtgMultiplayer;

internal static class TeamEntryWireTests
{
    private static int checks;

    private static void Check(bool condition, string label)
    {
        checks++;
        if (!condition) throw new Exception(label);
    }

    public static void Main()
    {
        byte revision = WireProtocol.Revision;
        byte[] assignment = new byte[TeamEntryWire.AssignmentSize + 16];
        Check(assignment.Length == 68 && TeamEntryWire.CompatibilityOffset == 48, "TeamEntry compatibility layout");
        assignment[4] = 3;
        assignment[5] = 1;
        assignment[7] = revision;
        // Exercise GUIDs whose low eight bytes are all zero; the entire identity is meaningful.
        assignment[23] = 1; assignment[39] = 2; assignment[40] = 3;
        Array.Copy(BitConverter.GetBytes(WireProtocol.CompatibilityRevision), 0, assignment,
            TeamEntryWire.CompatibilityOffset, 4);
        Check(TeamEntryWire.Valid(assignment, revision), "waiting assignment is valid");
        assignment[44] = 1;
        Check(TeamEntryWire.Valid(assignment, revision), "host entry grant is valid");
        assignment[44] = 2;
        Check(!TeamEntryWire.Valid(assignment, revision), "unknown grant is rejected");
        assignment[44] = 0;
        Check(!TeamEntryWire.Valid(null, revision), "null is rejected");
        for (int length = 0; length <= assignment.Length + 1; length++)
            if (length != assignment.Length)
            {
                byte[] other = new byte[length];
                Array.Copy(assignment, other, Math.Min(assignment.Length, length));
                Check(!TeamEntryWire.Valid(other, revision), "wrong size " + length);
            }
        assignment[45] = 1;
        Check(TeamEntryWire.Valid(assignment, revision), "selected checkpoint deflate is valid");
        assignment[45] = 2;
        Check(!TeamEntryWire.Valid(assignment, revision), "unknown checkpoint selection is rejected");
        assignment[45] = 0;
        assignment[46] = 1;
        Check(TeamEntryWire.Valid(assignment, revision), "selected visual shell is valid");
        assignment[46] = 2;
        Check(!TeamEntryWire.Valid(assignment, revision), "unknown shell selection is rejected");
        assignment[46] = 0;
        assignment[47] = 1;
        Check(TeamEntryWire.Valid(assignment, revision), "registered poof selection");
        assignment[47] = 2;
        Check(!TeamEntryWire.Valid(assignment, revision), "unknown poof selection");
        assignment[47] = 0;
        assignment[7]--;
        Check(!TeamEntryWire.Valid(assignment, revision), "old revision cannot bypass waiting");
        assignment[7] = revision;
        foreach (int foreign in new[] { 0, WireProtocol.CompatibilityRevision - 1, WireProtocol.CompatibilityRevision + 1 })
        {
            Array.Copy(BitConverter.GetBytes(foreign), 0, assignment, TeamEntryWire.CompatibilityOffset, 4);
            Check(!TeamEntryWire.Valid(assignment, revision), "foreign compatibility " + foreign);
            assignment[44] = 1;
            Check(!TeamEntryWire.Valid(assignment, revision), "foreign grant " + foreign);
            assignment[44] = 0;
        }
        Array.Copy(BitConverter.GetBytes(WireProtocol.CompatibilityRevision), 0, assignment,
            TeamEntryWire.CompatibilityOffset, 4);
        assignment[5] = 0;
        Check(!TeamEntryWire.Valid(assignment, revision), "host slot cannot be assigned");
        assignment[5] = 4;
        Check(!TeamEntryWire.Valid(assignment, revision), "out of range slot");
        assignment[5] = 3;
        assignment[6] = 2;
        Check(TeamEntryWire.Valid(assignment, revision), "recovery assignment remains supported");
        assignment[6] = 3;
        Check(!TeamEntryWire.Valid(assignment, revision), "unknown recovery mode");
        assignment[6] = 0;
        assignment[4] = 9;
        Check(!TeamEntryWire.Valid(assignment, revision), "wrong message");
        Console.WriteLine("TEAM_ENTRY_WIRE PASS checks=" + checks);
    }
}
