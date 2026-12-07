namespace JJ.JewelCad.Domain.Text;

/// <summary>Which family a typeface belongs to, so a browser can group fonts and a preset can ask for "a script".</summary>
public enum FontFamilyCategory
{
    Serif = 0,
    SansSerif = 1,
    Script = 2,
    Decorative = 3,
    Display = 4,
    Monospace = 5,
    Symbol = 6,
    Unknown = 7
}

/// <summary>Where a font came from, which is what decides whether it may be redistributed or embedded in a template.</summary>
public enum FontOrigin
{
    /// <summary>Installed in the operating system's font directory. Usable on this machine; never redistributable.</summary>
    SystemInstalled = 0,

    /// <summary>Shipped inside the application under a licence that permits it. Redistributable within the terms.</summary>
    Bundled = 1,

    /// <summary>A single-file font loaded for one session from a path the user chose.</summary>
    UserSupplied = 2
}

/// <summary>How redundant glyph detail is reduced, because a 0.2 mm minimum feature cannot hold a hairline serif.</summary>
public enum GlyphSimplification
{
    /// <summary>Keep every contour the font provides.</summary>
    None = 0,

    /// <summary>Remove contours whose enclosed area is below the minimum feature size.</summary>
    RemoveTinyContours = 1,

    /// <summary>Remove small contours and drop vertices whose removal moves the outline by less than the tolerance.</summary>
    RemoveTinyContoursAndSimplify = 2
}

/// <summary>Where text sits relative to the surface it is applied to.</summary>
public enum TextPlacementMode
{
    /// <summary>Free-standing in the document plane. Curves at Z = 0, solids extruded along +Z.</summary>
    Planar = 0,

    /// <summary>Wrapped around a cylinder, such as a ring band or a bangle's outer face.</summary>
    Cylindrical = 1,

    /// <summary>Mapped onto a general surface through a provided parameterisation.</summary>
    Mapped = 2,

    /// <summary>Planar lettering distributed along a circular arc.</summary>
    Arc = 3
}

/// <summary>How a letterform becomes metal.</summary>
public enum TextRelief
{
    /// <summary>Curves only: an outline for the user to extrude themselves.</summary>
    Outline = 0,

    /// <summary>Letterforms stand proud of the surface as solid prisms.</summary>
    Raised = 1,

    /// <summary>The letterform is cut into the material. Represented as the negative cavity, not a boolean result.</summary>
    Recessed = 2,

    /// <summary>The letterform's face is level with the surrounding surface, left as the cut-away material.</summary>
    Flush = 3
}

/// <summary>The horizontal placement of a line relative to its anchor point.</summary>
public enum TextAlignment
{
    Left = 0,
    Centre = 1,
    Right = 2,
    Justified = 3
}

/// <summary>Which edge of a letter's own height the anchor sits on.</summary>
public enum TextBaseline
{
    /// <summary>Anchor on the baseline of the first line: the standard for a name across a ring.</summary>
    Baseline = 0,

    /// <summary>Anchor on the middle of the cap height, centring the text on a band's midline.</summary>
    Middle = 1,

    /// <summary>Anchor on the top of the cap height.</summary>
    Top = 2
}

/// <summary>
/// Monogram layout presets. Each is a distinct arrangement, not a restyling: a stacked monogram and a script monogram
/// differ in how the letters relate to each other, which is a geometry question rather than a font question.
/// </summary>
public enum MonogramLayout
{
    /// <summary>Three initials side by side at one size.</summary>
    Block = 0,

    /// <summary>The surname initial larger in the middle, flanked by two smaller initials.</summary>
    Diamond = 1,

    /// <summary>The initial of the first name larger and overlapping the others.</summary>
    Overlapping = 2,

    /// <summary>Initials on two lines, as on a cufflink or a signet face.</summary>
    Stacked = 3,

    /// <summary>A single large initial with two smaller initials either side at baseline height.</summary>
    Classical = 4
}
