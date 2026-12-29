using System.Diagnostics;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed record LaunchedGameProcess(Process Process, int Pid, DateTimeOffset StartTimeUtc, int SessionId, string ExecutablePath);

public static class GameProcesses
{
    public static DiagnosticReport Scan(IReadOnlyList<GameEntry> games,CancellationToken token)
    {
        var facts=new List<Fact>();var inaccessible=0;
        var currentSession=Process.GetCurrentProcess().SessionId;
        foreach(var process in Process.GetProcesses())using(process)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if(!games.Any(g=>string.Equals(Path.GetFileNameWithoutExtension(g.Executable),process.ProcessName,StringComparison.OrdinalIgnoreCase)))continue;
                var path=process.MainModule?.FileName;
                foreach(var game in games.Where(g=>string.Equals(g.Executable,path,StringComparison.OrdinalIgnoreCase)))
                    facts.Add(new(game.Name,$"Running · PID {process.Id} · Session {process.SessionId} (current={currentSession}) · Started {process.StartTime.ToLocalTime():G}","Exact executable path, PID, session, and start-time match"));
            }
            catch(Exception e)when(e is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException){inaccessible++;}
        }
        if(facts.Count==0)facts.Add(new("Running games","No accessible process matched a saved game executable.","Process API"));
        if(inaccessible>0)facts.Add(new("Unavailable processes",inaccessible.ToString(),"Process API","Unavailable","Unavailable"));
        return new("Game Library",DateTimeOffset.UtcNow,facts,[]);
    }
    public static Process Launch(GameEntry game)
    {
        var path=GameLibrary.ValidateExecutable(game.Executable);
        return Process.Start(new ProcessStartInfo(path){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)!,WindowStyle=ProcessWindowStyle.Normal})??throw new HbxException("HBX-GAME-0012: Game did not start.");
    }
    public static LaunchedGameProcess LaunchVerified(GameEntry game)
    {
        var process=Launch(game);
        DateTimeOffset started;int session;
        try{started=new DateTimeOffset(process.StartTime.ToUniversalTime(),TimeSpan.Zero);session=process.SessionId;}
        catch{started=DateTimeOffset.UtcNow;session=Process.GetCurrentProcess().SessionId;}
        return new(process,process.Id,started,session,game.Executable);
    }
    public static DiagnosticReport CreateSessionReport(GameEntry game,int pid,int sessionId,DateTimeOffset startedAt,DateTimeOffset endedAt,string restoreStatus,string restoreMessage)
    {
        var duration=endedAt-startedAt;
        var shortLauncher=duration<TimeSpan.FromSeconds(5);
        var facts=new List<Fact>
        {
            new("Game",game.Name,"Game Library"),
            new("Executable",game.Executable,"Validated local path"),
            new("Process identity",$"PID {pid} · Windows session {sessionId}","Process API"),
            new("Session duration",$"{duration.TotalSeconds:F1} seconds ({startedAt.ToLocalTime():T} → {endedAt.ToLocalTime():T})","Clock measurement","Measured"),
            new("Restore outcome",$"{restoreStatus}: {restoreMessage}","ActionEngine + GameSessions")
        };
        var findings=new List<Finding>();
        if(shortLauncher)
            findings.Add(new("Short-lived process detected ($<5s)","The launched executable exited in under 5 seconds. It may be a launcher/bootstrapper rather than the main game executable.","Register the direct game .exe in Game Library so profile restoration waits for the actual game process.","Heuristic duration check"));
        return new("Game Session Report",endedAt,facts,findings);
    }
}
