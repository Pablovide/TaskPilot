namespace TaskPilot.Api.Http;

/// <summary>
/// Marks an action that reads its <c>multipart/form-data</c> body itself (streamed, no model binding), so the runtime OpenAPI
/// document can still describe it as a multipart body with a single binary part (see the operation transformer in Program.cs).
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class MultipartFileBodyAttribute(string partName) : Attribute
{
    public string PartName { get; } = partName;
}
