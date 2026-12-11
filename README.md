# Singulink.IO.FileSystem

[![Chat on Discord](https://img.shields.io/discord/906246067773923490)](https://discord.gg/EkQhJFsBu6)
[![View nuget packages](https://img.shields.io/nuget/v/Singulink.IO.FileSystem.svg)](https://www.nuget.org/packages/Singulink.IO.FileSystem/)
[![Build and Test](https://github.com/Singulink/Singulink.IO.FileSystem/workflows/build%20and%20test/badge.svg)](https://github.com/Singulink/Singulink.IO.FileSystem/actions?query=workflow%3A%22build+and+test%22)
[![View documentation](https://img.shields.io/badge/View-Documentation-blue)](https://www.singulink.com/Docs/Singulink.IO.FileSystem/)

> [!IMPORTANT]
> **`Singulink.IO.FileSystem` v3 contains breaking changes.** Non-empty directory paths always normalize with a trailing separator character. See the [upgrade guide](https://www.singulink.com/Docs/Singulink.IO.FileSystem/articles/upgrading/upgrading-to-3.html) for full details.

**Singulink.IO.FileSystem** is a reliable cross-platform library that provides strongly-typed file/directory path manipulation and file system access in .NET. It encourages developers to code with explicit intent, so that their applications work seamlessly and bug free on both Unix and Windows file systems under all conditions. `System.IO.*` has numerous pitfalls that make most file system code out in the wild fragile in edge cases. It also behaves differently on Unix and Windows file systems; this library handles those differences so you don't have to worry about them.

### About Singulink

We are a small team of engineers and designers dedicated to building beautiful, functional and well-engineered software solutions. We offer very competitive rates as well as fixed-price contracts and welcome inquiries to discuss any custom development / project support needs you may have.

This package is part of our **Singulink Libraries** collection. Visit https://github.com/Singulink to see our full list of publicly available libraries and other open-source projects.

## Installation

The package is available on NuGet - simply install the `Singulink.IO.FileSystem` package.

**Supported Runtimes**: .NET 10.0+

## Further Reading

Please head over to the [project documentation site](https://www.singulink.com/Docs/Singulink.IO.FileSystem/) to view articles, examples and the fully documented API.
