namespace Mavrix.Common.Dataverse.Options
{
	/// <summary>
	/// Options that control how Dataverse write requests are sent.
	/// </summary>
	public sealed record DataverseWriteOptions : DataverseRequestOptions
	{
		/// <summary>
		/// Gets the custom business logic to bypass.
		/// </summary>
		public DataverseBypassLogic? BypassBusinessLogic { get; init; }

		/// <summary>
		/// Gets the plug-in step IDs whose custom logic should be bypassed.
		/// </summary>
		public IReadOnlyList<Guid>? BypassStepIds { get; init; }

		/// <summary>
		/// Gets whether to suppress asynchronous Power Automate flow callbacks.
		/// </summary>
		public bool? SuppressPowerAutomateFlows { get; init; }

		/// <summary>
		/// Gets whether duplicate detection should be suppressed.
		/// </summary>
		public bool? SuppressDuplicateDetection { get; init; }

		/// <summary>
		/// Gets a tag sent as a URL query parameter and made available to plug-ins during request processing.
		/// </summary>
		public string? Tag { get; init; }

		internal string AppendTagToUri(string uri)
		{
			if (Tag is null)
			{
				return uri;
			}

			ArgumentException.ThrowIfNullOrWhiteSpace(Tag);

			var fragmentIndex = uri.IndexOf('#');
			var uriWithoutFragment = fragmentIndex >= 0 ? uri[..fragmentIndex] : uri;
			var fragment = fragmentIndex >= 0 ? uri[fragmentIndex..] : string.Empty;
			var hasQuery = uriWithoutFragment.Contains('?');
			var separator = !hasQuery
				? "?"
				: uriWithoutFragment.EndsWith('?') || uriWithoutFragment.EndsWith('&') ? string.Empty : "&";

			return $"{uriWithoutFragment}{separator}tag={Uri.EscapeDataString(Tag)}{fragment}";
		}

		internal KeyValuePair<string, string>[] GetHeaders()
		{
			var typedHeaders = new List<KeyValuePair<string, string>>();

			if (BypassBusinessLogic is DataverseBypassLogic bypassLogic)
			{
				const DataverseBypassLogic allValues = DataverseBypassLogic.CustomSync | DataverseBypassLogic.CustomAsync;
				if ((bypassLogic & ~allValues) != 0)
				{
					throw new ArgumentOutOfRangeException(nameof(BypassBusinessLogic), "Unsupported bypass logic value.");
				}

				if (bypassLogic != DataverseBypassLogic.None)
				{
					var value = bypassLogic switch
					{
						DataverseBypassLogic.CustomSync => "CustomSync",
						DataverseBypassLogic.CustomAsync => "CustomAsync",
						_ => "CustomSync,CustomAsync"
					};
					typedHeaders.Add(new KeyValuePair<string, string>("MSCRM.BypassBusinessLogicExecution", value));
				}
			}

			if (BypassStepIds is { Count: > 0 } stepIds)
			{
				if (stepIds.Any(stepId => stepId == Guid.Empty))
				{
					throw new ArgumentException("Bypass step IDs cannot contain an empty GUID.", nameof(BypassStepIds));
				}

				typedHeaders.Add(new KeyValuePair<string, string>(
					"MSCRM.BypassBusinessLogicExecutionStepIds",
					string.Join(",", stepIds)));
			}

			if (SuppressPowerAutomateFlows is bool suppressFlows)
			{
				typedHeaders.Add(new KeyValuePair<string, string>(
					"MSCRM.SuppressCallbackRegistrationExpanderJob",
					suppressFlows.ToString().ToLowerInvariant()));
			}

			if (SuppressDuplicateDetection is bool suppressDuplicateDetection)
			{
				typedHeaders.Add(new KeyValuePair<string, string>(
					"MSCRM.SuppressDuplicateDetection",
					suppressDuplicateDetection.ToString().ToLowerInvariant()));
			}

			return ToHeaders(typedHeaders);
		}

		internal static DataverseWriteOptions? Merge(DataverseWriteOptions? defaults, DataverseWriteOptions? operation)
		{
			if (defaults is null)
			{
				return operation;
			}

			if (operation is null)
			{
				return defaults;
			}

			var additionalHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			if (defaults.AdditionalHeaders is not null)
			{
				foreach (var header in defaults.AdditionalHeaders)
				{
					additionalHeaders[header.Key] = header.Value;
				}
			}

			if (operation.AdditionalHeaders is not null)
			{
				foreach (var header in operation.AdditionalHeaders)
				{
					additionalHeaders[header.Key] = header.Value;
				}
			}

			return defaults with
			{
				CallerObjectId = operation.CallerObjectId ?? defaults.CallerObjectId,
				BypassBusinessLogic = operation.BypassBusinessLogic ?? defaults.BypassBusinessLogic,
				BypassStepIds = operation.BypassStepIds ?? defaults.BypassStepIds,
				SuppressPowerAutomateFlows = operation.SuppressPowerAutomateFlows ?? defaults.SuppressPowerAutomateFlows,
				SuppressDuplicateDetection = operation.SuppressDuplicateDetection ?? defaults.SuppressDuplicateDetection,
				Tag = operation.Tag ?? defaults.Tag,
				AdditionalHeaders = additionalHeaders
			};
		}
	}
}
