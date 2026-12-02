using Mavrix.Common.Dataverse.Context;

namespace Mavrix.Common.Dataverse.Testing
{
	/// <summary>
	/// Builds Dataverse execution contexts for tests, either in memory or as a JSON message body.
	/// </summary>
	/// <remarks>
	/// Defaults to stage 40 and no operation timestamp. IDs are always supplied explicitly.
	/// Build creates independent context, target and image collections, but attribute values and parent
	/// contexts retain their supplied references. No server behavior or image population is inferred.
	/// BuildJson supports only the value types documented on <see cref="BuildJson"/> and throws for anything else.
	/// </remarks>
	public sealed class DataverseContextBuilder
	{
		private readonly string _messageName;
		private readonly string _entityName;
		private readonly Guid _entityId;
		private readonly Entity? _target;
		private readonly DataCollection _inputParameters = [];
		private readonly Dictionary<string, Entity> _preImages = new(StringComparer.OrdinalIgnoreCase);
		private readonly Dictionary<string, Entity> _postImages = new(StringComparer.OrdinalIgnoreCase);
		private int _stage = 40;
		private DateTimeOffset? _operationCreatedOn;
		private DataverseExecutionContext? _parentContext;
		private Guid _requestId;
		private Guid _organizationId;
		private Guid _userId;

		/// <summary>
		/// Creates a builder for a message. Create/Update get an Entity target; Delete gets an EntityReference;
		/// other messages have no inferred target and can use WithInputParameter.
		/// </summary>
		public DataverseContextBuilder(string messageName, string entityName, Guid entityId)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(messageName);
			ArgumentException.ThrowIfNullOrWhiteSpace(entityName);
			_messageName = messageName;
			_entityName = entityName;
			_entityId = entityId;
			if (messageName.Equals("Create", StringComparison.OrdinalIgnoreCase) || messageName.Equals("Update", StringComparison.OrdinalIgnoreCase))
			{
				_target = new Entity { LogicalName = entityName, Id = entityId };
			}
			else if (messageName.Equals("Delete", StringComparison.OrdinalIgnoreCase))
			{
				_inputParameters["Target"] = new EntityReference { LogicalName = entityName, Id = entityId };
			}
		}

		/// <summary>Creates a Create-message builder.</summary>
		public static DataverseContextBuilder Create(string entityName, Guid entityId) => new("Create", entityName, entityId);

		/// <summary>Creates an Update-message builder.</summary>
		public static DataverseContextBuilder Update(string entityName, Guid entityId) => new("Update", entityName, entityId);

		/// <summary>Creates a Delete-message builder with an EntityReference target.</summary>
		public static DataverseContextBuilder Delete(string entityName, Guid entityId) => new("Delete", entityName, entityId);

		/// <summary>Sets an attribute, preserving explicit null rather than omitting it.</summary>
		public DataverseContextBuilder WithTargetAttribute(string name, object? value)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(name);
			if (_target is null || _inputParameters.Contains("Target"))
			{
				throw new InvalidOperationException("Target attributes require a Create or Update message without a replacement Target input parameter.");
			}
			_target.Attributes[name] = value;
			return this;
		}

		/// <summary>Sets an arbitrary input parameter, including a replacement Target.</summary>
		public DataverseContextBuilder WithInputParameter(string name, object? value)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(name);
			_inputParameters[name] = value;
			return this;
		}

		/// <summary>Adds or replaces a named pre-image.</summary>
		public DataverseContextBuilder WithPreImage(Entity image, string name = "PreImage")
		{
			ArgumentNullException.ThrowIfNull(image);
			ArgumentException.ThrowIfNullOrWhiteSpace(name);
			_preImages[name] = image;
			return this;
		}

		/// <summary>Adds or replaces a named post-image.</summary>
		public DataverseContextBuilder WithPostImage(Entity image, string name = "PostImage")
		{
			ArgumentNullException.ThrowIfNull(image);
			ArgumentException.ThrowIfNullOrWhiteSpace(name);
			_postImages[name] = image;
			return this;
		}

		/// <summary>Sets an attribute on a named pre-image, creating that image if absent.</summary>
		public DataverseContextBuilder WithPreImageAttribute(string name, object? value, string imageName = "PreImage")
		{
			SetImageAttribute(_preImages, name, value, imageName);
			return this;
		}

		/// <summary>Sets an attribute on a named post-image, creating that image if absent.</summary>
		public DataverseContextBuilder WithPostImageAttribute(string name, object? value, string imageName = "PostImage")
		{
			SetImageAttribute(_postImages, name, value, imageName);
			return this;
		}

		/// <summary>Sets the execution pipeline stage.</summary>
		public DataverseContextBuilder WithStage(int stage) { _stage = stage; return this; }

		/// <summary>Sets the operation timestamp, or leaves it absent with null.</summary>
		public DataverseContextBuilder WithOperationCreatedOn(DateTimeOffset? value) { _operationCreatedOn = value; return this; }

		/// <summary>Sets the parent context reference.</summary>
		public DataverseContextBuilder WithParentContext(DataverseExecutionContext? value) { _parentContext = value; return this; }

		/// <summary>Sets the request identifier.</summary>
		public DataverseContextBuilder WithRequestId(Guid value) { _requestId = value; return this; }

		/// <summary>Sets the organization identifier.</summary>
		public DataverseContextBuilder WithOrganizationId(Guid value) { _organizationId = value; return this; }

		/// <summary>Sets the user identifier.</summary>
		public DataverseContextBuilder WithUserId(Guid value) { _userId = value; return this; }

		/// <summary>Builds a context without serializing or deserializing any data.</summary>
		public DataverseExecutionContext Build()
		{
			var input = new DataCollection();
			if (_target is not null)
			{
				input["Target"] = CopyEntity(_target);
			}
			foreach (var pair in _inputParameters)
			{
				input[pair.Key] = pair.Key.Equals("Target", StringComparison.OrdinalIgnoreCase)
					? pair.Value switch
					{
						Entity entity => CopyEntity(entity),
						EntityReference reference => new EntityReference { LogicalName = reference.LogicalName, Id = reference.Id, Name = reference.Name },
						_ => pair.Value
					}
					: pair.Value;
			}
			var context = new DataverseExecutionContext
			{
				MessageName = _messageName,
				PrimaryEntityName = _entityName,
				PrimaryEntityId = _entityId,
				Stage = _stage,
				OperationCreatedOn = _operationCreatedOn,
				RequestId = _requestId,
				OrganizationId = _organizationId,
				UserId = _userId,
				ParentContext = _parentContext,
				InputParameters = input
			};
			foreach (var pair in _preImages) context.PreEntityImages[pair.Key] = CopyEntity(pair.Value);
			foreach (var pair in _postImages) context.PostEntityImages[pair.Key] = CopyEntity(pair.Value);
			return context;
		}

		/// <summary>
		/// Builds the context as a Dataverse JSON (DataContract JSON) message body, as posted to Service Bus.
		/// </summary>
		/// <remarks>
		/// Only the modeled context properties are written. Supported attribute and parameter values are
		/// <see langword="null"/>, <see cref="string"/>, <see cref="bool"/>, <see cref="int"/>, <see cref="long"/>,
		/// <see cref="decimal"/>, finite <see cref="double"/>, <see cref="Guid"/>, UTC <see cref="DateTime"/>,
		/// <see cref="DateTimeOffset"/>, <see cref="OptionSetValue"/>, <see cref="EntityReference"/>, <see cref="Money"/>,
		/// <see cref="EntityCollection"/> and, as parameters, <see cref="Entity"/>.
		/// Other values throw <see cref="NotSupportedException"/> rather than being guessed.
		/// </remarks>
		/// <returns>The JSON message body.</returns>
		public string BuildJson() => DataverseContextJsonWriter.Write(Build());

		private void SetImageAttribute(Dictionary<string, Entity> images, string name, object? value, string imageName)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(name);
			ArgumentException.ThrowIfNullOrWhiteSpace(imageName);
			if (!images.TryGetValue(imageName, out var image))
			{
				image = new Entity { LogicalName = _entityName, Id = _entityId };
				images.Add(imageName, image);
			}
			image.Attributes[name] = value;
		}

		private static Entity CopyEntity(Entity entity)
		{
			var copy = new Entity { LogicalName = entity.LogicalName, Id = entity.Id };
			foreach (var pair in entity.Attributes) copy.Attributes[pair.Key] = pair.Value;
			foreach (var pair in entity.FormattedValues) copy.FormattedValues[pair.Key] = pair.Value;
			return copy;
		}
	}
}
