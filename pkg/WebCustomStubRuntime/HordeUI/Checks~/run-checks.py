#!/usr/bin/env python3
"""Compile production Horde UI files against deterministic Unity/Harmony doubles."""
from pathlib import Path
from tempfile import TemporaryDirectory
from xml.sax.saxutils import quoteattr
import subprocess


HERE = Path(__file__).resolve().parent
SOURCES = [
    HERE / "Program.cs",
    HERE / "Doubles.cs",
    HERE / "RenderChecks.cs",
    HERE.parent / "HordeOrderUIGeometry.cs",
    HERE.parent / "HordeOrderUILayout.cs",
    HERE.parent / "HordeOrderUIRuntime.cs",
]

with TemporaryDirectory(prefix="oc2-horde-ui-checks-", dir="/private/tmp") as temp:
    project = Path(temp) / "Checks.csproj"
    includes = "\n".join("    <Compile Include=" + quoteattr(str(source)) + " />" for source in SOURCES)
    project.write_text(
        '<Project Sdk="Microsoft.NET.Sdk">\n'
        '  <PropertyGroup>\n'
        '    <OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework>\n'
        '    <LangVersion>4</LangVersion><EnableDefaultCompileItems>false</EnableDefaultCompileItems>\n'
        '  </PropertyGroup>\n'
        '  <ItemGroup>\n' + includes + '\n  </ItemGroup>\n</Project>\n',
        encoding="utf-8",
    )
    subprocess.run(["dotnet", "run", "--project", str(project), "-v:quiet"], check=True)
