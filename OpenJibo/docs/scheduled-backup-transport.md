# Signed scheduled backup transport

The detached runner accepts HTTPS poll and upload adapters from
`scheduled-backup-transport.js`. The caller supplies the trusted provider
origin, provisioned signing material and a request deadline. The client
verifies TLS, rejects redirects and caps reply bodies at 4 KiB. Test-only
credentials are generated inside the loopback fixture or supplied by the
owning test process.

1. The client signs an empty `OpenJiboBackup_1.Poll` request at `POST /`.
2. For a captured archive, the client signs a JSON manifest with `uploadId`,
   `bytes` and `sha256` at `POST /` using
   `OpenJiboBackup_1.AuthorizeUpload`. The .NET runtime caps this body at
   256 bytes, checks the signed operation and payload, and gives the configured
   authorizer the verified stable robot ID and the manifest.
3. A successful authorization returns a short-lived `uploadToken`. The client
   streams the file to `PUT /v1/robot-backup/uploads/{uploadId}` on the same
   origin with that token and the manifest's content length. The receipt must
   match the upload ID, byte count and digest for the runner to report success.

The authorization operation is disabled without an explicitly configured
authorizer. The provider still needs to issue and atomically redeem tokens
for the exact current reservation, verify the file before publishing it, and
return the committed receipt. The loopback fixture supplies synthetic responses
and checks the actual HTTPS wire. It exercises neither a physical export nor a
live storage service.
