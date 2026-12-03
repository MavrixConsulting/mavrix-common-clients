namespace Mavrix.Common.Dataverse.DTO
{
	/// <summary>
	/// Represents the downloaded contents and metadata of a Dataverse file column.
	/// </summary>
	/// <remarks>
	/// The <see cref="Content"/> stream is read directly from the HTTP response and must be disposed to release the underlying connection.
	/// </remarks>
	/// <param name="content">Stream containing the file contents.</param>
	/// <param name="fileName">Name of the file, when provided by Dataverse.</param>
	/// <param name="mimeType">MIME type of the file, when provided by Dataverse.</param>
	/// <param name="fileSize">Size of the file in bytes, when provided by Dataverse.</param>
	public sealed class DataverseFile(Stream content, string? fileName, string? mimeType, long? fileSize) : IDisposable, IAsyncDisposable
	{
		/// <summary>
		/// Gets the stream containing the file contents.
		/// </summary>
		public Stream Content { get; } = content;

		/// <summary>
		/// Gets the name of the file.
		/// </summary>
		public string? FileName { get; } = fileName;

		/// <summary>
		/// Gets the MIME type of the file.
		/// </summary>
		public string? MimeType { get; } = mimeType;

		/// <summary>
		/// Gets the size of the file in bytes.
		/// </summary>
		public long? FileSize { get; } = fileSize;

		/// <summary>
		/// Reads the remaining file contents into a byte array.
		/// </summary>
		/// <param name="cancellationToken">Token to cancel the operation.</param>
		/// <returns>The file contents.</returns>
		public async ValueTask<byte[]> ReadAllBytesAsync(CancellationToken cancellationToken)
		{
			using var buffer = FileSize is > 0 and <= int.MaxValue ? new MemoryStream((int)FileSize.Value) : new MemoryStream();
			await Content.CopyToAsync(buffer, cancellationToken);
			return buffer.ToArray();
		}

		/// <inheritdoc />
		public void Dispose() => Content.Dispose();

		/// <inheritdoc />
		public ValueTask DisposeAsync() => Content.DisposeAsync();
	}
}
