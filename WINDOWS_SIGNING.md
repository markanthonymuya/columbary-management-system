# Windows 11 trusted release

Smart App Control requires either a favorable Microsoft cloud reputation or an
Authenticode signature issued by a certificate authority in the Microsoft
Trusted Root Program. A self-signed certificate does not satisfy this
requirement on ordinary user computers.

## Recommended distribution choices

1. Microsoft Store distribution provides the most reliable warning-free
   installation because Microsoft signs the accepted package.
2. For direct ZIP distribution, obtain a trusted organization code-signing
   certificate or use Microsoft Artifact Signing where available.
3. Use the same verified publisher identity for every release.

## Build and sign

Install the trusted certificate, including its private key, in the Personal
certificate store. Then run:

```powershell
.\scripts\Publish-SignedRelease.ps1 -CertificateThumbprint '40_HEXADECIMAL_CHARACTERS'
```

The script:

- publishes the Release build;
- signs the executable and all Columbary assemblies with SHA-256;
- adds an RFC 3161 timestamp;
- verifies every signature with the Windows Authenticode policy;
- creates SHA-256 checksums; and
- produces a signed ZIP under `outputs`.

Never place a PFX file or its password in the repository. Certificate files are
excluded by `.gitignore`.
