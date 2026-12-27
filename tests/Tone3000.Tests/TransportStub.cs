// The library tests validate capture files, not MIDI transport.
// CloDocument's UploadRecord method is not invoked in this standalone project.
namespace Gp200.Replica;
public sealed record WireRecord(ushort Type,byte[] Value);
