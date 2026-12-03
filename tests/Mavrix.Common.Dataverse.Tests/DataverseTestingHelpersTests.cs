using Mavrix.Common.Dataverse.Batch;
using Mavrix.Common.Dataverse.Context;
using Mavrix.Common.Dataverse.CustomAttributes;
using Mavrix.Common.Dataverse.DTO;
using Mavrix.Common.Dataverse.Options;
using Mavrix.Common.Dataverse.Testing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using System.Text.Json;
using System.Text.Json.Serialization;
using Xunit;

namespace Mavrix.Common.Dataverse.Tests
{
	public class DataverseTestingHelpersTests
	{
		[Fact]
		public async Task Handler_Using_Injected_Batch_Service_Can_Be_Asserted_With_A_Recorder()
		{
			var recorded = new RecordingDataverseChangeSet(new JsonSerializerOptions());
			var batchService = Substitute.For<IDataverseBatchService>();
			batchService.CreateChangeSet().Returns(recorded);
			var handler = new EntryHandler(batchService);
			var context = DataverseContextBuilder.Update("test_entry", Guid.NewGuid())
				.WithTargetAttribute("statuscode", new OptionSetValue { Value = 2 })
				.Build();

			await handler.RunAsync(context, CancellationToken.None);

			Assert.Equal(2, Assert.Single(recorded.Creates<TestEntry>()).StatusCode);
			Assert.Equal(1, recorded.ExecutionCount);
			batchService.Received(1).CreateChangeSet();
		}

		[Fact]
		public async Task Injected_Batch_Service_Can_Return_A_Substituted_Fluent_ChangeSet()
		{
			var changeSet = Substitute.For<IDataverseChangeSet>();
			changeSet.Create(Arg.Any<TestEntry>(), Arg.Any<int?>(), Arg.Any<DataverseWriteOptions?>()).Returns(changeSet);
			var batchService = Substitute.For<IDataverseBatchService>();
			batchService.CreateChangeSet().Returns(changeSet);
			var services = new ServiceCollection();
			services.AddSingleton(batchService);
			services.AddTransient<EntryHandler>();
			using var provider = services.BuildServiceProvider();
			var context = DataverseContextBuilder.Update("test_entry", Guid.NewGuid())
				.WithTargetAttribute("statuscode", new OptionSetValue { Value = 2 })
				.Build();
			using var cancellation = new CancellationTokenSource();

			await provider.GetRequiredService<EntryHandler>().RunAsync(context, cancellation.Token);

			changeSet.Received(1).Create(
				Arg.Is<TestEntry>(entry => entry.StatusCode == 2),
				Arg.Any<int?>(), Arg.Any<DataverseWriteOptions?>());
			await changeSet.Received(1).ExecuteAsync(cancellation.Token);
		}

		[Fact]
		public async Task Recorder_Captures_Typed_Calls_And_Real_Serialized_Operations_Without_Http()
		{
			var options = new JsonSerializerOptions { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
			var defaults = new DataverseWriteOptions
			{
				Tag = "default",
				AdditionalHeaders = new Dictionary<string, string> { ["x-default"] = "value" }
			};
			var recorded = new RecordingDataverseChangeSet(options, defaults);
			var batchService = Substitute.For<IDataverseBatchService>();
			batchService.CreateChangeSet(defaults).Returns(recorded);
			var id = Guid.NewGuid();
			var payload = new TestEntry { StatusCode = 2 };
			var key = new DataverseKey(id);
			var overrides = new DataverseWriteOptions { Tag = "override" };
			var result = new DataverseBatchResult
			{
				OperationResults = [new DataverseBatchOperationResult { ContentId = 1, StatusCode = 204, EntityId = id }]
			};
			recorded.Result = result;

			batchService.CreateChangeSet(defaults)
				.Create(payload, contentId: 1)
				.Update(key, payload, contentId: 2, options: overrides)
				.Upsert(key, payload, contentId: 3)
				.Delete<TestEntry>(key, contentId: 4);

			Assert.Equal(0, recorded.ExecutionCount);
			Assert.Same(payload, Assert.Single(recorded.Creates<TestEntry>()));
			Assert.Same(payload, Assert.Single(recorded.Updates<TestEntry>()));
			Assert.Same(payload, Assert.Single(recorded.Upserts<TestEntry>()));
			Assert.Empty(recorded.Creates<Contact>());
			Assert.Collection(recorded.RecordedOperations,
				op => Assert.Equal(HttpMethod.Post, op.Method),
				op => { Assert.Equal(HttpMethod.Patch, op.Method); Assert.Equal(key, op.Key); Assert.Same(overrides, op.Options); },
				op => Assert.Equal(HttpMethod.Put, op.Method),
				op => { Assert.Equal(HttpMethod.Delete, op.Method); Assert.Equal(typeof(TestEntry), op.TableType); Assert.Null(op.Payload); });
			Assert.Equal([1, 2, 3, 4], recorded.Operations.Select(operation => operation.ContentId));
			var update = recorded.Operations[1];
			Assert.Equal($"test_entries({id})?tag=override", update.Uri);
			Assert.Equal("*", update.Headers["If-Match"]);
			Assert.DoesNotContain("MSCRM.Tag", update.Headers.Keys);
			Assert.Equal("value", update.Headers["x-default"]);
			Assert.Null(recorded.Operations[3].Content);
			using var json = JsonDocument.Parse(await update.Content!.ReadAsStringAsync());
			Assert.Equal(2, json.RootElement.GetProperty("statuscode").GetInt32());
			Assert.False(json.RootElement.TryGetProperty("name", out _));
			Assert.Equal("test_entries?tag=default", recorded.Operations[0].Uri);
			Assert.DoesNotContain("MSCRM.Tag", recorded.Operations[0].Headers.Keys);

			using var cancellation = new CancellationTokenSource();
			Assert.Same(result, await recorded.ExecuteAsync(cancellation.Token));
			Assert.Equal(1, recorded.ExecutionCount);
			Assert.Equal(cancellation.Token, recorded.LastCancellationToken);
		}

		[Fact]
		public async Task Recorder_Propagates_Failures_And_Cancellation_And_Counts_Attempts()
		{
			var recorded = new RecordingDataverseChangeSet(new JsonSerializerOptions());
			recorded.Create(new TestEntry());
			var failure = new InvalidOperationException("Simulated execution failure");
			recorded.ExecuteHandler = _ => ValueTask.FromException<DataverseBatchResult>(failure);
			Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(async () => await recorded.ExecuteAsync()));
			using var cancellation = new CancellationTokenSource();
			cancellation.Cancel();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await recorded.ExecuteAsync(cancellation.Token));
			Assert.Equal(2, recorded.ExecutionCount);
			Assert.Equal(cancellation.Token, recorded.LastCancellationToken);
		}

		[Fact]
		public async Task Recorder_Does_Not_Record_Invalid_Operations_Or_Execute_An_Empty_ChangeSet()
		{
			var recorded = new RecordingDataverseChangeSet(new JsonSerializerOptions());
			Assert.Throws<ArgumentNullException>(() => recorded.Create<TestEntry>(null!));
			Assert.Empty(recorded.RecordedOperations);
			Assert.Empty(recorded.Operations);
			await Assert.ThrowsAsync<ArgumentException>(async () => await recorded.ExecuteAsync());
		}

		[Fact]
		public void Context_Builder_Preserves_Typed_Values_Nulls_And_Sparse_Images()
		{
			var id = Guid.NewGuid();
			var reference = new EntityReference { LogicalName = "contact", Id = Guid.NewGuid() };
			var status = new OptionSetValue { Value = 2 };
			var parent = DataverseContextBuilder.Create("contact", reference.Id).Build();
			var timestamp = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
			var requestId = Guid.NewGuid();
			var organizationId = Guid.NewGuid();
			var userId = Guid.NewGuid();
			var context = DataverseContextBuilder.Update("test_entry", id)
				.WithTargetAttribute("statuscode", status)
				.WithTargetAttribute("contactid", reference)
				.WithTargetAttribute("cleared", null)
				.WithPreImageAttribute("statuscode", new OptionSetValue { Value = 1 })
				.WithPostImageAttribute("name", "after")
				.WithPostImageAttribute("name", "custom", "CustomImage")
				.WithInputParameter("Other", true)
				.WithStage(20)
				.WithOperationCreatedOn(timestamp)
				.WithParentContext(parent)
				.WithRequestId(requestId)
				.WithOrganizationId(organizationId)
				.WithUserId(userId)
				.Build();

			Assert.Equal("Update", context.MessageName);
			Assert.Equal(id, context.PrimaryEntityId);
			Assert.Equal("test_entry", context.PrimaryEntityName);
			Assert.Equal(id, context.Target!.Id);
			Assert.Same(status, context.Target.Attributes["STATUSCODE"]);
			Assert.Same(reference, context.Target.Attributes["contactid"]);
			Assert.True(context.Target.Attributes.Contains("cleared"));
			Assert.Null(context.Target.Attributes["cleared"]);
			Assert.False(context.Target.Attributes.Contains("missing"));
			Assert.False(context.PreImage!.Attributes.Contains("contactid"));
			Assert.Equal(1, context.PreImage.Attributes.GetValueOrNull<OptionSetValue>("statuscode")!.Value);
			Assert.Equal("after", context.PostImage!.Attributes["name"]);
			Assert.Equal("custom", context.PostEntityImages.GetValueOrNull<Entity>("CustomImage")!.Attributes["name"]);
			Assert.Equal(true, context.InputParameters["Other"]);
			Assert.Same(parent, context.ParentContext);
			Assert.Equal(timestamp, context.OperationCreatedOn);
			Assert.Equal(20, context.Stage);
			Assert.Equal(requestId, context.RequestId);
			Assert.Equal(organizationId, context.OrganizationId);
			Assert.Equal(userId, context.UserId);
		}

		[Fact]
		public void Context_Builder_Separates_Collections_Between_Builds_And_Does_Not_Infer_Images()
		{
			var image = new Entity { LogicalName = "contact", Id = Guid.NewGuid() };
			image.Attributes["name"] = "before";
			image.FormattedValues["name"] = "formatted";
			var builder = DataverseContextBuilder.Update("contact", image.Id)
				.WithTargetAttribute("name", "changed")
				.WithPreImage(image)
				.WithPostImage(image, "Custom");
			var first = builder.Build();
			first.Target!.Attributes["name"] = "mutated";
			first.PreImage!.Attributes["name"] = "mutated";
			var second = builder.Build();
			Assert.Equal("changed", second.Target!.Attributes["name"]);
			Assert.Equal("before", second.PreImage!.Attributes["name"]);
			Assert.Equal("formatted", second.PreImage.FormattedValues["name"]);
			Assert.Null(second.PostImage);
			Assert.NotNull(second.PostEntityImages.GetValueOrNull<Entity>("Custom"));
			var sparse = DataverseContextBuilder.Create("contact", image.Id).Build();
			Assert.Null(sparse.PreImage);
			Assert.Null(sparse.PostImage);
			Assert.Null(sparse.OperationCreatedOn);
		}

		[Fact]
		public void Delete_Uses_A_Reference_Target_And_Rejects_Target_Attributes()
		{
			var id = Guid.NewGuid();
			var builder = DataverseContextBuilder.Delete("contact", id);
			var context = builder.Build();
			var target = Assert.IsType<EntityReference>(context.InputParameters["Target"]);
			Assert.Equal(id, target.Id);
			Assert.Equal("contact", target.LogicalName);
			Assert.Null(context.Target);
			target.Id = Guid.Empty;
			Assert.Equal(id, Assert.IsType<EntityReference>(builder.Build().InputParameters["Target"]).Id);
			Assert.Throws<InvalidOperationException>(() => builder.WithTargetAttribute("name", "invalid"));
			var custom = new DataverseContextBuilder("CustomAction", "contact", id).WithInputParameter("Record", id).Build();
			Assert.False(custom.InputParameters.Contains("Target"));
			Assert.Equal(id, custom.InputParameters["Record"]);
			Assert.Throws<ArgumentException>(() => DataverseContextBuilder.Update("", id));
		}

		[Fact]
		public void Explicit_Target_Replaces_Inferred_Target_And_Is_Copied_On_Build()
		{
			var id = Guid.NewGuid();
			var target = new Entity { LogicalName = "contact", Id = id };
			target.Attributes["name"] = "explicit";
			var builder = DataverseContextBuilder.Update("contact", id)
				.WithInputParameter("target", target);

			builder.Build().Target!.Attributes["name"] = "mutated";

			Assert.Equal("explicit", builder.Build().Target!.Attributes["name"]);
			Assert.Throws<InvalidOperationException>(() => builder.WithTargetAttribute("name", "ignored"));
		}

		[Fact]
		public void BuildJson_Is_Parsed_Like_A_Handwritten_Dataverse_Message()
		{
			var id = Guid.NewGuid();
			var handwritten = $$$"""
				{"MessageName":"Update","PrimaryEntityName":"mavx_exit","PrimaryEntityId":"{{{id}}}","Stage":40,
				 "OperationCreatedOn":"/Date(1783468800000+0000)/",
				 "InputParameters":[{"key":"Target","value":{"__type":"Entity:http://schemas.microsoft.com/xrm/2011/Contracts","Id":"{{{id}}}","LogicalName":"mavx_exit","Attributes":[
				   {"key":"statuscode","value":{"__type":"OptionSetValue:http://schemas.microsoft.com/xrm/2011/Contracts","Value":2}}]}}],
				 "PreEntityImages":[{"key":"PreImage","value":{"Id":"{{{id}}}","LogicalName":"mavx_exit","Attributes":[{"key":"name","value":"old"}]}}]}
				""";
			var generated = DataverseContextBuilder.Update("mavx_exit", id)
				.WithOperationCreatedOn(DateTimeOffset.FromUnixTimeMilliseconds(1783468800000))
				.WithTargetAttribute("statuscode", new OptionSetValue { Value = 2 })
				.WithPreImageAttribute("name", "old")
				.BuildJson();

			var expected = Parse(handwritten);
			var actual = Parse(generated);

			Assert.Equal(expected.MessageName, actual.MessageName);
			Assert.Equal(expected.PrimaryEntityId, actual.PrimaryEntityId);
			Assert.Equal(expected.Stage, actual.Stage);
			Assert.Equal(expected.OperationCreatedOn, actual.OperationCreatedOn);
			Assert.Equal(expected.Target!.Id, actual.Target!.Id);
			Assert.Equal(2, actual.Target.Attributes.GetValueOrNull<OptionSetValue>("statuscode")!.Value);
			Assert.Equal("old", actual.PreImage!.Attributes["name"]);
			Assert.Contains("\"OperationCreatedOn\":\"/Date(1783468800000+0000)/\"", generated);
		}

		[Fact]
		public void BuildJson_Writes_Dataverse_Shapes_And_Round_Trips_Supported_Values()
		{
			var id = Guid.NewGuid();
			var sectionId = Guid.NewGuid();
			var lookupId = Guid.NewGuid();
			var date = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
			var json = DataverseContextBuilder.Update("mavx_occupation", id)
				.WithTargetAttribute("mavx_start_date", date)
				.WithTargetAttribute("mavx_union_section_id", new EntityReference { Id = sectionId, LogicalName = "mavx_union_section" })
				.WithTargetAttribute("mavx_end_date", null)
				.WithTargetAttribute("mavx_amount", new Money { Value = 12.5m })
				.WithTargetAttribute("mavx_count", 3)
				.WithTargetAttribute("mavx_active", true)
				.WithTargetAttribute("mavx_lookup_raw", lookupId)
				.WithPostImageAttribute("mavx_start_date", date)
				.BuildJson();

			using var document = JsonDocument.Parse(json);
			var root = document.RootElement;
			var target = root.GetProperty("InputParameters")[0].GetProperty("value");
			Assert.Equal("Entity:http://schemas.microsoft.com/xrm/2011/Contracts", target.GetProperty("__type").GetString());
			Assert.False(root.GetProperty("PostEntityImages")[0].GetProperty("value").TryGetProperty("__type", out _));
			Assert.Equal(JsonValueKind.Null, root.GetProperty("ParentContext").ValueKind);

			var context = Parse(json);
			var attributes = context.Target!.Attributes;
			Assert.Equal(new DateTimeOffset(date), attributes["mavx_start_date"]);
			Assert.Equal(sectionId, attributes.GetValueOrNull<EntityReference>("mavx_union_section_id")!.Id);
			Assert.True(attributes.Contains("mavx_end_date"));
			Assert.Null(attributes["mavx_end_date"]);
			Assert.False(attributes.Contains("mavx_occupation_type"));
			Assert.Equal(12.5m, attributes.GetValueOrNull<Money>("mavx_amount")!.Value);
			Assert.Equal(3, attributes["mavx_count"]);
			Assert.Equal(true, attributes["mavx_active"]);
			Assert.Equal(lookupId, attributes["mavx_lookup_raw"]);
			Assert.Equal(new DateTimeOffset(date), context.PostImage!.Attributes["mavx_start_date"]);
		}

		[Fact]
		public void BuildJson_Writes_Delete_Reference_Targets_And_Parent_Contexts()
		{
			var id = Guid.NewGuid();
			var parent = DataverseContextBuilder.Update("account", Guid.NewGuid()).WithStage(20).Build();

			var context = Parse(DataverseContextBuilder.Delete("contact", id).WithParentContext(parent).BuildJson());

			var target = context.InputParameters.GetValueOrNull<EntityReference>("Target")!;
			Assert.Equal(id, target.Id);
			Assert.Equal("contact", target.LogicalName);
			Assert.Equal(parent.PrimaryEntityId, context.ParentContext!.PrimaryEntityId);
			Assert.Equal(20, context.ParentContext.Stage);
		}

		[Fact]
		public void BuildJson_Rejects_Values_It_Cannot_Represent_Faithfully()
		{
			var id = Guid.NewGuid();

			Assert.Throws<NotSupportedException>(() => DataverseContextBuilder.Update("contact", id)
				.WithTargetAttribute("birthdate", new DateOnly(2000, 1, 1)).BuildJson());
			Assert.Throws<NotSupportedException>(() => DataverseContextBuilder.Update("contact", id)
				.WithTargetAttribute("birthdate", new DateTime(2000, 1, 1)).BuildJson());
			Assert.Throws<NotSupportedException>(() => DataverseContextBuilder.Update("contact", id)
				.WithTargetAttribute("custom", new object()).BuildJson());
		}

		private static DataverseExecutionContext Parse(string json) =>
			BinaryData.FromString(json).ToObjectFromJson<DataverseExecutionContext>()!;

		private sealed class EntryHandler(IDataverseBatchService batchService)
		{
			public async Task RunAsync(DataverseExecutionContext context, CancellationToken cancellationToken)
			{
				var status = context.Target!.Attributes.GetValueOrNull<OptionSetValue>("statuscode")!;
				await batchService.CreateChangeSet()
					.Create(new TestEntry { StatusCode = status.Value })
					.ExecuteAsync(cancellationToken);
			}
		}

		[DataverseSetName("test_entries")]
		private sealed class TestEntry : DataverseTable
		{
			public override Guid? Id { get; set; }
			[JsonPropertyName("statuscode")]
			public int StatusCode { get; set; }
			[JsonPropertyName("name")]
			public string? Name { get; set; }
		}
	}
}
