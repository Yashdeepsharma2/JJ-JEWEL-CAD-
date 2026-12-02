namespace JJ.JewelCad.Domain;

public enum ComponentRegenerationStatus
{
    Current,
    Dirty,
    Regenerating,
    Failed,
    MissingGeometry
}
