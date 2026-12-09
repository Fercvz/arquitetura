using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Bohrer.Revit.Infrastructure.RevitUi;

namespace Bohrer.Revit.Commands;

/// <summary>Habilita o botão somente com uma vista 3D ativa em um projeto.</summary>
public sealed class Active3DViewAvailability : IExternalCommandAvailability
{
    public bool IsCommandAvailable(UIApplication applicationData, CategorySet selectedCategories)
    {
        var uiDocument = applicationData.ActiveUIDocument;
        return uiDocument is not null
            && !uiDocument.Document.IsFamilyDocument
            && uiDocument.ActiveView is View3D { IsTemplate: false };
    }
}

/// <summary>Habilita o botão em vistas de modelo (plantas, cortes, elevações e 3D) de um projeto.</summary>
public sealed class ModelViewAvailability : IExternalCommandAvailability
{
    public bool IsCommandAvailable(UIApplication applicationData, CategorySet selectedCategories)
    {
        var uiDocument = applicationData.ActiveUIDocument;
        return uiDocument is not null
            && !uiDocument.Document.IsFamilyDocument
            && ViewGuards.IsModelView(uiDocument.ActiveView);
    }
}

/// <summary>Habilita o botão somente com uma planta de piso (ou estrutural) ativa em um projeto.</summary>
public sealed class FloorPlanAvailability : IExternalCommandAvailability
{
    public bool IsCommandAvailable(UIApplication applicationData, CategorySet selectedCategories)
    {
        var uiDocument = applicationData.ActiveUIDocument;
        return uiDocument is not null
            && !uiDocument.Document.IsFamilyDocument
            && uiDocument.ActiveView is ViewPlan { IsTemplate: false, ViewType: ViewType.FloorPlan or ViewType.EngineeringPlan or ViewType.AreaPlan };
    }
}

/// <summary>Habilita o botão com qualquer vista ativa de um projeto (não família).</summary>
public sealed class ProjectDocumentAvailability : IExternalCommandAvailability
{
    public bool IsCommandAvailable(UIApplication applicationData, CategorySet selectedCategories) =>
        applicationData.ActiveUIDocument is { Document.IsFamilyDocument: false };
}

/// <summary>Botão sempre habilitado, inclusive sem nenhum projeto aberto.</summary>
public sealed class AlwaysAvailable : IExternalCommandAvailability
{
    public bool IsCommandAvailable(UIApplication applicationData, CategorySet selectedCategories) => true;
}
