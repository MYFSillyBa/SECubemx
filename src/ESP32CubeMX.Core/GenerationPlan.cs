namespace ESP32CubeMX.Core;

public enum GenerationOperation { Create,Update,MergeUserCode,Preserve,Delete,Unchanged,Conflict }

/// <summary>One actual output action; null byte counts mean absent or unreadable.</summary>
public sealed record GenerationEntry(string Path,GenerationOperation Operation,string Reason,long? BeforeBytes,long? AfterBytes);

/// <summary>A read-only proposal. The execution data is held by the generator, never editable by UI callers.</summary>
public sealed class GenerationPlan
{
    private readonly List<GenerationEntry> _xiangmuJi=[];
    public string Directory { get; }
    public IReadOnlyList<GenerationEntry> Entries { get; }
    public bool CanExecute=>Failure is null;
    internal string ProjectJson { get; }
    internal Exception? Failure { get; private set; }
    internal Dictionary<string,byte[]?> Originals { get; }=new(StringComparer.Ordinal);
    internal Dictionary<string,string> Writes { get; }=new(StringComparer.Ordinal);
    internal List<string> Deletes { get; }=[];
    internal GenerationPlan(string directory,string projectJson)
    {
        Directory=directory;ProjectJson=projectJson;Entries=_xiangmuJi.AsReadOnly();
    }
    internal void Add(string path,GenerationOperation operation,string reason,long? before,long? after)
        =>_xiangmuJi.Add(new(path,operation,reason,before,after));
    internal void Conflict(string path,Exception error)
    {
        Failure??=error;Add(path,GenerationOperation.Conflict,error.Message,null,null);
    }
}
