/*
 *                     GNU AFFERO GENERAL PUBLIC LICENSE
 *                       Version 3, 19 November 2007
 *  Copyright (C) 2007 Free Software Foundation, Inc. <https://fsf.org/>
 *  Everyone is permitted to copy and distribute verbatim copies
 *  of this license document, but changing it is not allowed.
 */

using Emgu.CV;
using Emgu.CV.CvEnum;
using Emgu.CV.Structure;
using Emgu.CV.Util;
using System;
using System.Data;
using System.Drawing;
using EmguExtensions;

namespace UVtools.Core.Gerber.Primitives;

/// <summary>
/// A ring split by a cross shaped gap. It has no exposure parameter, it is always on, and what is under the gap stays
/// as it is.
/// </summary>
public class ThermalPrimitive : Primitive
{
    #region Constants
    public const byte Code = 7;

    /// <summary>
    /// Segments of the arcs in each quarter of the ring.
    /// </summary>
    private const int ArcSegments = 45;
    #endregion

    #region Properties
    public override string Name => "Thermal";

    /// <summary>
    /// Center X coordinate.
    /// 1
    /// </summary>
    public string CenterXExpression { get; set; } = "0";
    public float CenterX { get; set; }

    /// <summary>
    /// Center Y coordinate.
    /// 2
    /// </summary>
    public string CenterYExpression { get; set; } = "0";
    public float CenterY { get; set; }

    /// <summary>
    /// Outer diameter > inner diameter
    /// 3
    /// </summary>
    public string OuterDiameterExpression { get; set; } = "0";
    public float OuterDiameter { get; set; }

    /// <summary>
    /// Inner diameter ≥ 0
    /// 4
    /// </summary>
    public string InnerDiameterExpression { get; set; } = "0";
    public float InnerDiameter { get; set; }

    /// <summary>
    /// Gap thickness &lt; (outer diameter)/√2. The gaps are on the X and Y axes without rotation.
    /// 5
    /// </summary>
    public string GapThicknessExpression { get; set; } = "0";
    public float GapThickness { get; set; }

    /// <summary>
    /// Rotation angle, in degrees counterclockwise, a decimal.
    /// The primitive is rotated around the origin of the macro definition, i.e. the (0, 0) point of macro coordinates.
    /// 6
    /// </summary>
    public string RotationExpression { get; set; } = "0";
    public float Rotation { get; set; } = 0;
    #endregion

    protected ThermalPrimitive(GerberFormat document) : base(document) { }

    public ThermalPrimitive(GerberFormat document, string centerXExpression, string centerYExpression, string outerDiameterExpression, string innerDiameterExpression, string gapThicknessExpression, string rotationExpression = "0") : base(document)
    {
        CenterXExpression = centerXExpression;
        CenterYExpression = centerYExpression;
        OuterDiameterExpression = outerDiameterExpression;
        InnerDiameterExpression = innerDiameterExpression;
        GapThicknessExpression = gapThicknessExpression;
        RotationExpression = rotationExpression;
    }

    /// <summary>
    /// Gets whether the gap leaves something of the ring to draw.
    /// </summary>
    private bool HasArea => IsParsed && InnerDiameter >= 0 && OuterDiameter > InnerDiameter &&
                            GapThickness >= 0 && GapThickness * MathF.Sqrt(2) < OuterDiameter;

    public override void DrawFlashD3(Mat mat, PointF at, MCvScalar color, LineType lineType = LineType.EightConnected)
    {
        if (!HasArea) return;

        var outerRadius = OuterDiameter * Document.SizeScale / 2;
        var innerRadius = InnerDiameter * Document.SizeScale / 2;
        var halfGap = GapThickness * Document.SizeScale / 2;

        // The gap cuts the inner arc off when its corner is outside of the inner circle
        var hasInnerArc = halfGap * Math.Sqrt(2) < innerRadius;
        var points = new Point[ArcSegments + 1 + (hasInnerArc ? ArcSegments + 1 : 1)];

        var center = RotateAroundMacroOrigin(CenterX, CenterY, Rotation);
        for (var quarter = 0; quarter < 4; quarter++)
        {
            var rotation = Rotation % 360 + quarter * 90;
            var count = 0;

            var start = Math.Asin(halfGap / outerRadius);
            var step = (Math.PI / 2 - start * 2) / ArcSegments;
            for (var i = 0; i <= ArcSegments; i++)
            {
                points[count++] = GetPoint(outerRadius * Math.Cos(start + step * i), outerRadius * Math.Sin(start + step * i));
            }

            if (hasInnerArc)
            {
                start = Math.Asin(halfGap / innerRadius);
                step = (Math.PI / 2 - start * 2) / ArcSegments;
                for (var i = ArcSegments; i >= 0; i--)
                {
                    points[count++] = GetPoint(innerRadius * Math.Cos(start + step * i), innerRadius * Math.Sin(start + step * i));
                }
            }
            else
            {
                points[count] = GetPoint(halfGap, halfGap);
            }

            using var vector = new VectorOfPoint(points);
            CvInvoke.FillPoly(mat, vector, color, lineType);

            Point GetPoint(double x, double y)
            {
                var offset = RotateAroundMacroOrigin((float)x, (float)y, rotation);
                return Document.PositionMmToPx(at.X + center.X + offset.X, at.Y + center.Y + offset.Y);
            }
        }
    }

    public override RectangleF GetBoundsMm()
    {
        if (!HasArea) return RectangleF.Empty;
        return GetCenteredBoundsMm(RotateAroundMacroOrigin(CenterX, CenterY, Rotation), OuterDiameter * Document.SizeScale);
    }

    public override void ParseExpressions(params string[] args)
    {
        IsParsed = false;
        using var evaluator = new DataTable();
        if (!TryEvaluateLength(evaluator, CenterXExpression, args, out var centerX) ||
            !TryEvaluateLength(evaluator, CenterYExpression, args, out var centerY) ||
            !TryEvaluateLength(evaluator, OuterDiameterExpression, args, out var outerDiameter) ||
            !TryEvaluateLength(evaluator, InnerDiameterExpression, args, out var innerDiameter) ||
            !TryEvaluateLength(evaluator, GapThicknessExpression, args, out var gapThickness) ||
            !TryEvaluateExpression(evaluator, RotationExpression, args, out var rotation) ||
            rotation is < float.MinValue or > float.MaxValue)
        {
            return;
        }

        CenterX = centerX;
        CenterY = centerY;
        OuterDiameter = outerDiameter;
        InnerDiameter = innerDiameter;
        GapThickness = gapThickness;
        Rotation = (float)rotation;
        IsParsed = true;
    }
}
