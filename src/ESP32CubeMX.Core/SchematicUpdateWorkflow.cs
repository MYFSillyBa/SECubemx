using System.Text;
using System.Globalization;
using System.Text.Json;

namespace ESP32CubeMX.Core;

/// <summary>Prepares the existing three-way update from a live or saved schematic snapshot.</summary>
public static class SchematicUpdateWorkflow
{
    // Match the connector's eight-MiB payload limit. A saved file is data, not an instruction.
    public const long MaximumSavedSnapshotBytes = 8 * 1024 * 1024;

    public static async Task<SchematicSnapshot> ReadSavedSnapshotAsync(string path,CancellationToken token=default)
    {
        await using var stream = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,
            bufferSize:4096,FileOptions.Asynchronous|FileOptions.SequentialScan);
        if (stream.Length > MaximumSavedSnapshotBytes)
            throw new InvalidDataException("原理图快照超过 8 MiB，无法安全加载。");
        using var reader = new StreamReader(stream,Encoding.UTF8,detectEncodingFromByteOrderMarks:true,leaveOpen:true);
        return SchematicSnapshotReader.Parse(await reader.ReadToEndAsync(token));
    }

    /// <summary>Save the normalized connector data to a new local JSON file, without changing the project.</summary>
    public static async Task SaveSnapshotAsync(SchematicSnapshot snapshot,string path,CancellationToken token=default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var payload=new
        {
            schema=snapshot.Schema,
            source=new {application="JLCEDA Pro",projectId=snapshot.ProjectId,projectName=snapshot.ProjectName,
                schematicUuid=snapshot.SchematicUuid,clientVersion=snapshot.ClientVersion,
                capturedAt=snapshot.CapturedAt==DateTimeOffset.MinValue?null:snapshot.CapturedAt.ToString("O",CultureInfo.InvariantCulture)},
            components=snapshot.Components.Select(c=>new {reference=c.Reference,name=c.Name,footprint=c.Footprint,
                attributes=c.Attributes,pins=c.Pins.Select(p=>new{number=p.Number,name=p.Name,net=p.Net})})
        };
        byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(payload,new JsonSerializerOptions{WriteIndented=true});
        if(bytes.LongLength>MaximumSavedSnapshotBytes)bytes=JsonSerializer.SerializeToUtf8Bytes(payload);
        if(bytes.LongLength>MaximumSavedSnapshotBytes)throw new InvalidDataException("原理图快照超过 8 MiB，无法保存。");
        var restored=SchematicSnapshotReader.Parse(Encoding.UTF8.GetString(bytes));
        if(!string.IsNullOrWhiteSpace(snapshot.Hash)&&restored.Hash!=snapshot.Hash)
            throw new InvalidDataException("规范快照与原读取内容不一致，未保存文件。");

        string full=Path.GetFullPath(path);
        if(File.Exists(full))throw new IOException("已有同名文件。请选择新的快照文件名，避免覆盖之前保存的版本。");
        string temporary=full+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            await using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,
                bufferSize:4096,FileOptions.Asynchronous))
                await output.WriteAsync(bytes,token);
            token.ThrowIfCancellationRequested();
            File.Move(temporary,full,overwrite:false);
        }
        finally { if(File.Exists(temporary))File.Delete(temporary); }
    }

    public static SchematicSyncState EnsureLinked(ProjectConfig project,bool offline)
    {
        ArgumentNullException.ThrowIfNull(project);
        var state=project.SchematicSync ?? throw new InvalidDataException("当前工程未关联嘉立创EDA原理图。");
        if (offline && (string.IsNullOrWhiteSpace(state.ProjectId) || string.IsNullOrWhiteSpace(state.SchematicUuid)))
            throw new InvalidDataException("当前工程没有完整的项目和图纸来源标识。请通过实时连接或重新导入明确来源后，再使用离线更新。");
        if (offline && project.Target != state.Target)
            throw new InvalidDataException("当前工程的主控与原理图关联记录不一致，不能进行离线更新。");
        return state;
    }

    public static SchematicUpdatePlan Prepare(ProjectConfig current,SchematicSnapshot snapshot,bool offline=false)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var state=EnsureLinked(current,offline);
        if ((offline && string.IsNullOrWhiteSpace(snapshot.SchematicUuid)) || !SchematicSyncPlanner.SourceMatches(state,snapshot))
            throw new InvalidDataException("原理图与上次同步的工程或图纸来源不同，原工程未修改。请使用原关联图纸的快照。");

        var recognition=SchematicRecognizer.Recognize(snapshot);
        var controller=recognition.Controllers.FirstOrDefault(c =>
            c.Reference.Equals(state.ControllerRef,StringComparison.OrdinalIgnoreCase)
            && c.Target==state.Target
            && SchematicSyncPlanner.CompatiblePackage(state.PackageId,c.PackageId));
        if (controller is null)
            throw new InvalidDataException($"未在原理图中找到上次选择的主控 {state.ControllerRef}（{state.Target} / {state.PackageId}）。请确认主控型号和封装，或重新导入新工程。");
        var selected=SchematicRecognizer.Recognize(snapshot,controller);
        return SchematicSyncPlanner.PlanUpdate(current,selected);
    }
}
