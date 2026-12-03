using Mavrix.Common.Dataverse.Context;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Mavrix.Common.Dataverse.Testing
{
	/// <summary>
	/// Writes the DataContract JSON shape Dataverse uses for RemoteExecutionContext messages.
	/// </summary>
	internal static class DataverseContextJsonWriter
	{
		private const string ContractsNamespace = ":http://schemas.microsoft.com/xrm/2011/Contracts";
		private const int MaxParentDepth = 16;

		private static readonly JsonWriterOptions WriterOptions = new()
		{
			Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
		};

		public static string Write(DataverseExecutionContext context)
		{
			ArgumentNullException.ThrowIfNull(context);
			using var stream = new MemoryStream();
			using (var writer = new Utf8JsonWriter(stream, WriterOptions))
			{
				WriteContext(writer, context, depth: 0);
			}
			return Encoding.UTF8.GetString(stream.ToArray());
		}

		private static void WriteContext(Utf8JsonWriter writer, DataverseExecutionContext context, int depth)
		{
			if (depth > MaxParentDepth)
			{
				throw new InvalidOperationException("Parent context chain is too deep or cyclic.");
			}

			writer.WriteStartObject();
			writer.WritePropertyName("InputParameters");
			WriteParameters(writer, context.InputParameters);
			writer.WriteString("MessageName", context.MessageName);
			if (context.OperationCreatedOn is { } createdOn)
			{
				writer.WriteString("OperationCreatedOn", FormatDate(createdOn));
			}
			writer.WriteString("OrganizationId", context.OrganizationId);
			writer.WritePropertyName("ParentContext");
			if (context.ParentContext is null)
			{
				writer.WriteNullValue();
			}
			else
			{
				WriteContext(writer, context.ParentContext, depth + 1);
			}
			writer.WritePropertyName("PostEntityImages");
			WriteImages(writer, context.PostEntityImages);
			writer.WritePropertyName("PreEntityImages");
			WriteImages(writer, context.PreEntityImages);
			writer.WriteString("PrimaryEntityId", context.PrimaryEntityId);
			writer.WriteString("PrimaryEntityName", context.PrimaryEntityName);
			writer.WriteString("RequestId", context.RequestId);
			writer.WriteNumber("Stage", context.Stage);
			writer.WriteString("UserId", context.UserId);
			writer.WriteEndObject();
		}

		private static void WriteParameters(Utf8JsonWriter writer, DataCollection parameters)
		{
			writer.WriteStartArray();
			foreach (var pair in parameters)
			{
				writer.WriteStartObject();
				writer.WriteString("key", pair.Key);
				writer.WritePropertyName("value");
				if (pair.Value is Entity entity)
				{
					WriteEntity(writer, entity, includeType: true);
				}
				else
				{
					WriteValue(writer, pair.Value, pair.Key);
				}
				writer.WriteEndObject();
			}
			writer.WriteEndArray();
		}

		// Image values are declared as Entity in the SDK contract, so DataContract JSON omits the __type discriminator.
		private static void WriteImages(Utf8JsonWriter writer, DataCollection images)
		{
			writer.WriteStartArray();
			foreach (var pair in images)
			{
				if (pair.Value is not Entity image)
				{
					throw new NotSupportedException($"Entity image '{pair.Key}' must be an Entity.");
				}
				writer.WriteStartObject();
				writer.WriteString("key", pair.Key);
				writer.WritePropertyName("value");
				WriteEntity(writer, image, includeType: false);
				writer.WriteEndObject();
			}
			writer.WriteEndArray();
		}

		private static void WriteEntity(Utf8JsonWriter writer, Entity entity, bool includeType)
		{
			writer.WriteStartObject();
			if (includeType)
			{
				writer.WriteString("__type", nameof(Entity) + ContractsNamespace);
			}
			writer.WriteStartArray("Attributes");
			foreach (var pair in entity.Attributes)
			{
				writer.WriteStartObject();
				writer.WriteString("key", pair.Key);
				writer.WritePropertyName("value");
				WriteValue(writer, pair.Value, $"{entity.LogicalName}.{pair.Key}");
				writer.WriteEndObject();
			}
			writer.WriteEndArray();
			writer.WriteNull("EntityState");
			writer.WriteStartArray("FormattedValues");
			foreach (var pair in entity.FormattedValues)
			{
				if (pair.Value is not string formatted)
				{
					throw new NotSupportedException($"Formatted value '{entity.LogicalName}.{pair.Key}' must be a string.");
				}
				writer.WriteStartObject();
				writer.WriteString("key", pair.Key);
				writer.WriteString("value", formatted);
				writer.WriteEndObject();
			}
			writer.WriteEndArray();
			writer.WriteString("Id", entity.Id);
			writer.WriteStartArray("KeyAttributes");
			writer.WriteEndArray();
			writer.WriteString("LogicalName", entity.LogicalName);
			writer.WriteStartArray("RelatedEntities");
			writer.WriteEndArray();
			writer.WriteNull("RowVersion");
			writer.WriteEndObject();
		}

		private static void WriteValue(Utf8JsonWriter writer, object? value, string name)
		{
			switch (value)
			{
				case null:
					writer.WriteNullValue();
					break;
				case string text:
					writer.WriteStringValue(text);
					break;
				case bool boolean:
					writer.WriteBooleanValue(boolean);
					break;
				case int number:
					writer.WriteNumberValue(number);
					break;
				case long number:
					writer.WriteNumberValue(number);
					break;
				case decimal number:
					writer.WriteNumberValue(number);
					break;
				case double number when double.IsFinite(number):
					writer.WriteNumberValue(number);
					break;
				case Guid guid:
					writer.WriteStringValue(guid);
					break;
				case DateTime { Kind: DateTimeKind.Utc } dateTime:
					writer.WriteStringValue(FormatDate(new DateTimeOffset(dateTime)));
					break;
				case DateTime:
					throw new NotSupportedException($"DateTime value '{name}' must have DateTimeKind.Utc; otherwise use DateTimeOffset.");
				case DateTimeOffset dateTimeOffset:
					writer.WriteStringValue(FormatDate(dateTimeOffset));
					break;
				case OptionSetValue optionSet:
					writer.WriteStartObject();
					writer.WriteString("__type", nameof(OptionSetValue) + ContractsNamespace);
					writer.WriteNumber("Value", optionSet.Value);
					writer.WriteEndObject();
					break;
				case Money money:
					writer.WriteStartObject();
					writer.WriteString("__type", nameof(Money) + ContractsNamespace);
					writer.WriteNumber("Value", money.Value);
					writer.WriteEndObject();
					break;
				case EntityReference reference:
					writer.WriteStartObject();
					writer.WriteString("__type", nameof(EntityReference) + ContractsNamespace);
					writer.WriteString("Id", reference.Id);
					writer.WriteStartArray("KeyAttributes");
					writer.WriteEndArray();
					writer.WriteString("LogicalName", reference.LogicalName);
					if (reference.Name is null)
					{
						writer.WriteNull("Name");
					}
					else
					{
						writer.WriteString("Name", reference.Name);
					}
					writer.WriteNull("RowVersion");
					writer.WriteEndObject();
					break;
				case EntityCollection collection:
					writer.WriteStartObject();
					writer.WriteString("__type", nameof(EntityCollection) + ContractsNamespace);
					writer.WriteStartArray("Entities");
					foreach (var entity in collection.Entities)
					{
						WriteEntity(writer, entity, includeType: false);
					}
					writer.WriteEndArray();
					writer.WriteString("EntityName", collection.EntityName);
					writer.WriteString("MinActiveRowVersion", "-1");
					writer.WriteBoolean("MoreRecords", false);
					writer.WriteNull("PagingCookie");
					writer.WriteNumber("TotalRecordCount", -1);
					writer.WriteBoolean("TotalRecordCountLimitExceeded", false);
					writer.WriteEndObject();
					break;
				default:
					throw new NotSupportedException(
						$"Value '{name}' of type {value.GetType().FullName} cannot be written as Dataverse context JSON. " +
						"Date-only columns are DateTime values in Dataverse; supply a UTC DateTime or a DateTimeOffset.");
			}
		}

		// Matches the Dataverse wire format, e.g. /Date(1783468800000+0000)/.
		private static string FormatDate(DateTimeOffset value) =>
			string.Create(CultureInfo.InvariantCulture, $"/Date({value.ToUnixTimeMilliseconds()}+0000)/");
	}
}
