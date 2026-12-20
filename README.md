<h1><img src="logo/gwire-logo-bg.svg" alt="Gwire logo" width="64" /> Gwire</h1>

Gwire is a free, open-source editor for electric guitar and bass wiring diagrams. App is designed as web app, so it can run anywhere where can be run web assembly. That brings some technicalities, but nothing serious. It main "run home" is Github pages, but it can be ran locally: by code or see releases.


[Open Gwire in your browser](https://meshosk.github.io/gwire/) · [Download for Windows or macOS](https://github.com/meshosk/gwire/releases) · [Read the user guide](https://github.com/meshosk/gwire/wiki)

## Features

- Draw wiring diagrams with pickups, switches, pots, and other components.
- Database of parts and schemes from the [parts catalog](https://github.com/meshosk/gwire-parts-catalog), or start from an example diagram.
- Import/export as JSON
- Export as PDF
- Create custom components in the part editor. Both editors support undo and redo.
- Change switch and pot positions, trace connections, and preview which pickup coils contribute to the output.
- Import and export parts and diagrams as JSON. Export diagrams as PDF.
- You can see signal "spread" or "routing" for code debug. Signal routing is really simplified AC signal spreading where decibel are used for lows, mids a highs. This way you can check what each part change signal that reach jack line pin.
- MCP server - you can use AI for creating/design parts, schemes or debug them. Warning: needs huge context window.

## Run locally

Install the .NET 10 SDK and run this command from the repository root.

```sh
dotnet watch --project Gwire/Gwire.csproj run --launch-profile http
```

Open [localhost:5188](http://localhost:5188). For C# debugging in VS Code, use **Gwire: Hot Reload + WASM Debug** with Chrome and C# Dev Kit. See the [build and deployment notes](aidoc/build-and-deploy.md) for desktop packaging.

## MCP integration

The optional local MCP server lets AI clients search the catalog, edit diagrams, and check wiring in the running app. See the [MCP setup guide](Gwire.Mcp/README.md).

## License

[GNU General Public License v3.0](LICENCE.md)
