# Windows SDK headers (test data)

Unmodified copies of the mingw-w64 headers the Windows hosts' Media Foundation, Direct3D 11, IStream and OLE drag and
drop calls are checked against (`MediaFoundationAbiHeaderTests`, `OleDropTests`): every vtable slot, interface id,
attribute GUID, enum value and struct layout in `src/Shared/Windows/Portable/MediaFoundationAbi.cs` and
`OleDropAbi.cs` is counted again from them.

- Source: https://github.com/mingw-w64/mingw-w64, `mingw-w64-headers/include`, commit
  `1ab7bf398d6e72d16186026ec47b37768bfe57eb` (2026-12-28).
- Licenses: each file keeps its own header. mfapi.h, mfidl.idl, mfobjects.idl, objidlbase.idl, objidl.idl and oleidl.idl are public domain;
  the others come from Wine and are LGPL 2.1 or later. They are test data only: copied to the test output, never
  compiled into or shipped with a package.

To refresh, download the same file names from a newer commit into this folder and update the commit above.
