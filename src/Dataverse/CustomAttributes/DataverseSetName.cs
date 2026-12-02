using Mavrix.Common.Dataverse.DTO;
using System.Reflection;

namespace Mavrix.Common.Dataverse.CustomAttributes
{
	internal static class DataverseSetName
	{
		public static string Get<T>() where T : DataverseTable
		{
			var setNameAttribute = typeof(T).GetCustomAttribute<DataverseSetNameAttribute>();
			if (setNameAttribute is null || string.IsNullOrWhiteSpace(setNameAttribute.SetName))
			{
				throw new InvalidOperationException($"Type {typeof(T).Name} must be decorated with DataverseSetNameAttribute");
			}

			return setNameAttribute.SetName;
		}
	}
}
