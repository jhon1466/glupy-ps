using System;

namespace Bd2.Server.iServices;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class BatchEndpointAttribute : Attribute
{
	public string Path { get; }

	public BatchEndpointAttribute(string path = null)
	{
		Path = path;
	}
}
