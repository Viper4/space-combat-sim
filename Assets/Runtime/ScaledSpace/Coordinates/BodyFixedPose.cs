using System;
using SpaceStuff;
using UnityEngine;

public readonly struct BodyFixedPose
{
    private readonly Vector3d _rotationVector;
    private readonly double _rotationScalar;

    public ulong FixedStep { get; }
    public Vector3d RealCenterMeters { get; }
    public Vector3d RealLinearVelocityMetersPerSecond { get; }
    public Vector3d RealAngularVelocityRadiansPerSecond { get; }

    public Quaternion BodyToRealRotation => _rotationVector.sqrMagnitude == 0.0
        ? Quaternion.identity
        : new Quaternion((float)_rotationVector.x, (float)_rotationVector.y, (float)_rotationVector.z, (float)_rotationScalar);

    public BodyFixedPose(
        ulong fixedStep,
        Vector3d realCenterMeters,
        Quaternion bodyToRealRotation,
        Vector3d realLinearVelocityMetersPerSecond,
        Vector3d realAngularVelocityRadiansPerSecond)
    {
        RequireFinite(realCenterMeters, nameof(realCenterMeters));
        RequireFinite(realLinearVelocityMetersPerSecond, nameof(realLinearVelocityMetersPerSecond));
        RequireFinite(realAngularVelocityRadiansPerSecond, nameof(realAngularVelocityRadiansPerSecond));

        Vector3d rotationVector = new(bodyToRealRotation.x, bodyToRealRotation.y, bodyToRealRotation.z);
        double rotationScalar = bodyToRealRotation.w;
        double rotationLength = Math.Sqrt(rotationVector.sqrMagnitude + (rotationScalar * rotationScalar));
        if (!double.IsFinite(rotationLength) || rotationLength == 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(bodyToRealRotation), "Rotation must be finite and nonzero.");
        }

        _rotationVector = rotationVector / rotationLength;
        _rotationScalar = rotationScalar / rotationLength;
        FixedStep = fixedStep;
        RealCenterMeters = realCenterMeters;
        RealLinearVelocityMetersPerSecond = realLinearVelocityMetersPerSecond;
        RealAngularVelocityRadiansPerSecond = realAngularVelocityRadiansPerSecond;
    }

    public Vector3d BodyToRealPointMeters(Vector3d bodyPointMeters)
    {
        RequireFinite(bodyPointMeters, nameof(bodyPointMeters));
        return RequireRepresentable(RealCenterMeters + Rotate(bodyPointMeters, _rotationVector));
    }

    public Vector3d RealToBodyPointMeters(Vector3d realPointMeters)
    {
        RequireFinite(realPointMeters, nameof(realPointMeters));
        return RequireRepresentable(Rotate(realPointMeters - RealCenterMeters, -_rotationVector));
    }

    public Vector3d RealVelocityAtRealPointMetersPerSecond(Vector3d realPointMeters)
    {
        RequireFinite(realPointMeters, nameof(realPointMeters));
        return RequireRepresentable(RealLinearVelocityMetersPerSecond
            + Vector3d.Cross(RealAngularVelocityRadiansPerSecond, realPointMeters - RealCenterMeters));
    }

    private Vector3d Rotate(Vector3d offsetMeters, Vector3d rotationVector)
    {
        Vector3d cross = 2.0 * Vector3d.Cross(rotationVector, offsetMeters);
        return offsetMeters + (_rotationScalar * cross) + Vector3d.Cross(rotationVector, cross);
    }

    private static void RequireFinite(Vector3d value, string parameterName)
    {
        if (!IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(parameterName, "Vector components must be finite.");
        }
    }

    private static Vector3d RequireRepresentable(Vector3d result)
    {
        if (!IsFinite(result))
        {
            throw new OverflowException("The result cannot be represented as a finite vector.");
        }

        return result;
    }

    private static bool IsFinite(Vector3d value)
    {
        return double.IsFinite(value.x) && double.IsFinite(value.y) && double.IsFinite(value.z);
    }
}
