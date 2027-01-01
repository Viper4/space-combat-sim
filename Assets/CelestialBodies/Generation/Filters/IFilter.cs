using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public interface IFilter
{
    public float Evaluate(Vector3 point);
}