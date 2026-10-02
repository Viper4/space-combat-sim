using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public class DestroyDelay : MonoBehaviour
{
[FormerlySerializedAs("delay")]
    [SerializeField]
    private float _delay = 5;

    private void Start()
    {
        Destroy(gameObject, _delay);
    }
}