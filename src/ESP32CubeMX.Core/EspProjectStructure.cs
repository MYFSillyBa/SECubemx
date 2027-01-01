using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ESP32CubeMX.Core;

/// <summary>Ensure a loaded project can be traversed safely before the desktop replaces its active project.</summary>
internal static class EspProjectStructure
{
    private sealed record Field(PropertyInfo Property,NullabilityInfo Shape);
    private static readonly ConcurrentDictionary<Type,Field[]> Fields=new();
    private static Field[] SerializableFields(Type type)=>Fields.GetOrAdd(type,static t=>
    {
        var context=new NullabilityInfoContext();
        return t.GetProperties(BindingFlags.Public|BindingFlags.Instance)
            .Where(p=>p.GetMethod is not null&&p.SetMethod is not null&&p.GetIndexParameters().Length==0&&p.GetCustomAttribute<JsonIgnoreAttribute>() is null)
            .Select(p=>new Field(p,context.Create(p))).ToArray();
    });

    public static void Check(ProjectConfig project)=>CheckObject(project,"$");

    private static void CheckObject(object dto,string path)
    {
        foreach(var field in SerializableFields(dto.GetType()))
            CheckValue(field.Property.GetValue(dto),field.Shape,path+"."+field.Property.Name);
    }
    private static void CheckValue(object? value,NullabilityInfo shape,string path)
    {
        if(value is null)
        {
            if(shape.ReadState==NullabilityState.NotNull)throw new InvalidDataException($"ESP 工程字段 {path} 不能为 null。");
            return;
        }
        if(value is string||value.GetType().IsValueType)return;
        if(value is IDictionary dictionary)
        {
            var v=shape.GenericTypeArguments.LastOrDefault();
            if(v is null||v.Type.IsValueType)return;
            foreach(DictionaryEntry entry in dictionary)
                CheckValue(entry.Value,v,path+"["+JsonSerializer.Serialize(entry.Key.ToString())+"]");
        }
        else if(value is IEnumerable collection)
        {
            var e=shape.ElementType??shape.GenericTypeArguments.FirstOrDefault();
            if(e is null||e.Type.IsValueType)return;
            int i=0;foreach(var item in collection){CheckValue(item,e,$"{path}[{i}]");i++;}
        }
        else if(value.GetType().Assembly==typeof(ProjectConfig).Assembly)CheckObject(value,path);
    }
}
