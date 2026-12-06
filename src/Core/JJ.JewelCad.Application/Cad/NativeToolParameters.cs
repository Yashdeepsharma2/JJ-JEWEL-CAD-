using JJ.JewelCad.Domain.Text;
namespace JJ.JewelCad.Application.Cad;

public enum NativeProposalTool { Ornament, Bracelet, Bangle, Kada, SolidText, EngraveText, EmbossText, Nameplate, Pattern, Connector, Material, LibraryComponent, OriginalMotif, ParameterEdit }
public sealed record NativeOrnamentProposal(NativeOrnamentKind Kind, NativeOrnamentDimensions Dimensions);
public sealed record NativeBandProposal(double InnerDiameterMm, double WidthMm, double ThicknessMm, double OvalRatio);
public sealed record NativeTextProposal(string Content, string FontFamily, string FontStyle, double SizeMm, double DepthMm,
    double OriginXmm, double OriginYmm, double OriginZmm, double RotationDegrees, double FlatteningToleranceMm);
public sealed record NativeNameplateProposal(NativeTextProposal Text, NameplateOutline Outline, NameplateAttachment Attachment,
    double PlateThicknessMm, double BorderMm, double LengthMm, double WidthMm, double CornerRadiusMm, double ChainHoleDiameterMm);
public sealed record NativeMaterialProposal(string AppearanceId, int Version);


public sealed record SmartLibraryComponentProposal(string DefinitionId, int DefinitionVersion, Dictionary<string,double> Values,
    double Xmm, double Ymm, double Zmm, double RotationDegrees);

public sealed record NativeParameterEditProposal(string ParameterName, JJ.JewelCad.Domain.JewelleryParameterEditMode Mode, double Value);
