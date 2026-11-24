using System.Collections.Generic;
using Godot;

internal sealed class ProgressionServiceFactory
{
    internal ProgressionService Build(UnitProgress progression, ProgressionContentCatalog catalog)
    {
        var service = new ProgressionService();
        service.SetupWithCatalog(progression, catalog);
        return service;
    }
}
