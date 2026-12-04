# Detached scheduled backup runner

The Node runner processes one authenticated scheduled backup poll. A null poll
means no work is due. A command supplies an upload ID. The runner accepts a
binary capture stream, writes it to a size-bounded private spool, and sends the
archive path, byte count, SHA-256 and upload ID to an injected upload adapter.
A successful adapter receipt must match the upload ID, byte count and digest.

The caller supplies an existing POSIX state directory owned by the process
user, a maximum byte count, and poll, capture and upload adapters. The poll
adapter owns authentication for the signed `OpenJiboBackup_1.Poll` operation.
The capture adapter owns the archive export. The upload adapter owns server
authentication and receipt validation. The runner supports the stock Node
6.9.2 runtime and current Node in the detached fixture.

The runner records the upload ID before capture. A second poll for the same
ID skips capture and upload, including after a lost or mismatched receipt.
A replacement lease can supply a different upload ID. The runner removes the
spool when the attempt returns. An abrupt process exit can leave an incomplete
spool in the private attempt directory. Recovery can inspect that directory
while the marker continues to suppress blind replay.

The supplied fixtures use synthetic capture and upload adapters. A stock
archive export, a provider-authenticated upload adapter and physical recovery
still need qualification before the runner can be installed.

The signed HTTPS protocol is covered by a separate loopback fixture.
[Signed scheduled backup transport](scheduled-backup-transport.md)
