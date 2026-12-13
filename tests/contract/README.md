# Contract files

The loader (C) and the tool (C#) are two programs that must read the same small files the same
way. These files are that agreement, written down once and read by the tests of both sides:

- `cfg/NAME.cfg` is a loader settings file, byte for byte (some have a BOM, some have Unix line
  ends, on purpose). `cfg/NAME.expect` is one line saying what is in effect once the loader has
  read it: `enabled= k1dc= memfix= width= height= ui= uifonts= uirows= savefix=`.

Readers: `tests/Relight.Core.Tests/ContractTests.cs` (through `LoaderConfig.Parse`) and
`native/tests/host_tests.c` (through `rl_cfg_parse`; `eng/native.ps1` passes the folder).

To add a case, add the two files. A case that one side reads differently fails that side's tests.
