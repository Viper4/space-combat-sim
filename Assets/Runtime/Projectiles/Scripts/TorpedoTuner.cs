using System;
using GameKit.Dependencies.Utilities;
using SpaceStuff;
using UnityEngine;
using UnityEngine.Serialization;
using Random = UnityEngine.Random;

public class TuningTorpedoTuner : MonoBehaviour
{
    [Header("Scene References")]

[FormerlySerializedAs("torpedoPrefab")]
    [SerializeField]
    private GameObject _torpedoPrefab;

[FormerlySerializedAs("target")]
    [SerializeField]
    private RadarTarget _target;

[FormerlySerializedAs("spectateIndex")]
    [SerializeField]
    private int _spectateIndex = 0;

[FormerlySerializedAs("spectateDesiredMarker")]
    [SerializeField]
    private Transform _spectateDesiredMarker;

    [SerializeField]
    Transform spectateForwardMarker;

    [Header("TuningTorpedo Spawn Area")]

[FormerlySerializedAs("minDistance")]
    [SerializeField]
    private float _minDistance;

[FormerlySerializedAs("maxDistance")]
    [SerializeField]
    private float _maxDistance;

    [Header("Target Scenario")]

[FormerlySerializedAs("targetMaxSpeed")]
    [SerializeField]
    private float _targetMaxSpeed = 50f;

[FormerlySerializedAs("targetMaxAcceleration")]
    [SerializeField]
    private float _targetMaxAcceleration = 5f;

    [Header("TuningTorpedo Initial State")]

[FormerlySerializedAs("torpedoMaxSpeed")]
    [SerializeField]
    private float _torpedoMaxSpeed = 50f;

[FormerlySerializedAs("torpedoMaxAngularSpeed")]
    [SerializeField]
    private float _torpedoMaxAngularSpeed = 25f;

[FormerlySerializedAs("useInitialGenome")]
    [SerializeField]
    private bool _useInitialGenome = false;

[FormerlySerializedAs("initialP")]
    [SerializeField]
    [ConditionalHide("_useInitialGenome")]
    private float _initialP = -1f;

[FormerlySerializedAs("initialI")]
    [SerializeField]
    [ConditionalHide("_useInitialGenome")]
    private float _initialI = -1f;

[FormerlySerializedAs("initialD")]
    [SerializeField]
    [ConditionalHide("_useInitialGenome")]
    private float _initialD = -1f;

[FormerlySerializedAs("initialNC")]
    [SerializeField]
    [ConditionalHide("_useInitialGenome")]
    private float _initialNC = -1f;

    [Header("Genetic Algorithm")]

[FormerlySerializedAs("populationSize")]
    [SerializeField]
    private int _populationSize = 50;

[FormerlySerializedAs("maxGenerations")]
    [SerializeField]
    private int _maxGenerations = 100;

[FormerlySerializedAs("eliteCount")]
    [SerializeField]
    private int _eliteCount = 2;

[FormerlySerializedAs("tournamentSize")]
    [SerializeField]
    private int _tournamentSize = 3;

[FormerlySerializedAs("mutationChance")]
    [SerializeField]
    [Range(0f, 1f)]
    private float _mutationChance = 0.25f;

[FormerlySerializedAs("pMutationStrength")]
    [SerializeField]
    private float _pMutationStrength = 1f;
[FormerlySerializedAs("iMutationStrength")]
    [SerializeField]
    private float _iMutationStrength = 1f;
[FormerlySerializedAs("dMutationStrength")]
    [SerializeField]
    private float _dMutationStrength = 1f;
[FormerlySerializedAs("nCMutationStrength")]
    [SerializeField]
    private float _nCMutationStrength = 1f;

    [Header("Simulation")]

[FormerlySerializedAs("maxTime")]
    [SerializeField]
    private float _maxTime = 120f;

[FormerlySerializedAs("timeScale")]
    [SerializeField]
    private float _timeScale = 2f;

    [Header("PID Search Bounds")]

[FormerlySerializedAs("proportionalRange")]
    [SerializeField]
    private Vector2 _proportionalRange = new(0f, 100f);

[FormerlySerializedAs("integralRange")]
    [SerializeField]
    private Vector2 _integralRange = new(0f, 1f);

[FormerlySerializedAs("derivativeRange")]
    [SerializeField]
    private Vector2 _derivativeRange = new(0f, 50f);

[FormerlySerializedAs("navigationConstantRange")]
    [SerializeField]
    private Vector2 _navigationConstantRange = new(0.5f, 10f);

    [Header("Best Result")]

[FormerlySerializedAs("bestP")]
    [SerializeField]
    private float _bestP;

[FormerlySerializedAs("bestI")]
    [SerializeField]
    private float _bestI;

[FormerlySerializedAs("bestD")]
    [SerializeField]
    private float _bestD;

[FormerlySerializedAs("bestNavConstant")]
    [SerializeField]
    private float _bestNavConstant;

[FormerlySerializedAs("bestFitness")]
    [SerializeField]
    private float _bestFitness = float.MinValue;

    private TuningTorpedo[] _torpedoes;

    private int _generation;
[FormerlySerializedAs("numAlive")]
    [SerializeField]
    private int _numAlive;
    private float _generationStartTime;

    private Vector3d _targetAcceleration;

    // Shared scenario state for every torpedo in a _generation.
    private Vector3 _sharedSpawnPosition;
    private Quaternion _sharedSpawnRotation;
    private Vector3d _sharedInitialVelocity;
    private Vector3 _sharedInitialAngularVelocity;

    private struct Genome
    {
        public float p;
        public float i;
        public float d;
        public float nC;

        public Genome(float p, float i, float d, float nC)
        {
            this.p = p;
            this.i = i;
            this.d = d;
            this.nC = nC;
        }
    }

    private void Start()
    {
        Time.timeScale = _timeScale;

        _torpedoes = new TuningTorpedo[_populationSize];

        SpawnGeneration();
    }

    private void Update()
    {
        if (GameManager.Instance.inputActions.Player.Primary.WasPressedThisFrame())
        {
            _spectateIndex = (_spectateIndex + 1) % _populationSize;
            bool foundTorpedo = false;
            for (int i = _spectateIndex; i < _populationSize; i++)
            {
                if (_torpedoes[i].gameObject.activeSelf)
                {
                    _spectateIndex = i;
                    foundTorpedo = true;
                    break;
                }
            }
            if (!foundTorpedo)
            {
                for (int i = 0; i < _spectateIndex; i++)
                {
                    if (_torpedoes[i].gameObject.activeSelf)
                    {
                        _spectateIndex = i;
                        foundTorpedo = true;
                        break;
                    }
                }
            }
            SetSpectateCamera(foundTorpedo);
        }
    }

    private void FixedUpdate()
    {
        if (_numAlive <= 0)
            return;

        UpdateTarget();
        UpdateSpectateMarkers();

        if (Time.time - _generationStartTime >= _maxTime)
        {
            EndGeneration();
        }
    }

    private void SetSpectateCamera(bool haveTorpedo)
    {
        if (!haveTorpedo)
        {
            _spectateIndex = -1;
            Camera.main.transform.position = new Vector3(0, 0, -50f);
            return;
        }
    }

    private void UpdateSpectateMarkers()
    {
        if (_spectateIndex < 0)
            return;

        Camera.main.transform.position = _torpedoes[_spectateIndex].transform.position + new Vector3(0f, 0f, -25f);
        _spectateDesiredMarker.position = _torpedoes[_spectateIndex].transform.position;
        spectateForwardMarker.position = _torpedoes[_spectateIndex].transform.position + _torpedoes[_spectateIndex].transform.forward;
        
        _spectateDesiredMarker.rotation = Quaternion.LookRotation(_torpedoes[_spectateIndex].desiredForward);
        spectateForwardMarker.rotation = Quaternion.LookRotation(_torpedoes[_spectateIndex].transform.forward);
    }

    private void SpawnGeneration()
    {
        ResetScenario();

        /*
         * Generate the torpedo scenario ONCE.
         *
         * Every torpedo in this _generation receives these exact same
         * position, rotation, velocity, and angular velocity values.
         */
        float randomDistance = Random.Range(_minDistance, _maxDistance);
        _sharedSpawnPosition = Random.onUnitSphere * randomDistance;
        _sharedSpawnRotation = Random.rotation;

        _sharedInitialVelocity = Random.insideUnitSphere.ToVector3d() * _torpedoMaxSpeed;
        _sharedInitialAngularVelocity = Random.insideUnitSphere * _torpedoMaxAngularSpeed;

        Genome initialGenome = new Genome(_initialP, _initialI, _initialD, _initialNC);
        Debug.Log($"Spawning first _generation {_generation + 1} {randomDistance}m away from _target.");

        for (int i = 0; i < _populationSize; i++)
        {
            TuningTorpedo torpedo = Instantiate(_torpedoPrefab, _sharedSpawnPosition, _sharedSpawnRotation).GetComponent<TuningTorpedo>();
            torpedo.name = $"Torpedo {i}";
            _torpedoes[i] = torpedo;

            ScaledTransform scaledTransform = torpedo.GetComponent<ScaledTransform>();

            /*
             * All _torpedoes start at exactly the same position.
             */
            scaledTransform.realPosition = _sharedSpawnPosition.ToVector3d();

            /*
             * All _torpedoes start with exactly the same velocity.
             */
            torpedo.scaledRigidbody.velocity = _sharedInitialVelocity;

            /*
             * All _torpedoes start with exactly the same angular velocity.
             */
            torpedo.scaledRigidbody.angularVelocity = _sharedInitialAngularVelocity;

            /*
             * Ignore Unity physics collisions with every torpedo
             * that was spawned before this one.
             */
            IgnoreCollisionsWithPrev(i);
            if (_useInitialGenome)
            {
                Genome mutatedGenome = Mutate(initialGenome, true);
                torpedo.SetPIDGains(
                    mutatedGenome.p,
                    mutatedGenome.i,
                    mutatedGenome.d
                );
                torpedo.navigationConstant = mutatedGenome.nC;
            }
            else
            {
                torpedo.SetPIDGains(
                    Random.Range(_proportionalRange.x, _proportionalRange.y),
                    Random.Range(_integralRange.x, _integralRange.y),
                    Random.Range(_derivativeRange.x, _derivativeRange.y)
                );
                torpedo.navigationConstant = Random.Range(_navigationConstantRange.x, _navigationConstantRange.y);
            }

            torpedo.OnDetonated += OnTuningTorpedoHit;

            torpedo.Activate(_target, 0.75f);
        }

        _numAlive = _populationSize;
        _generationStartTime = Time.time;
    }

    private void ResetGeneration()
    {
        ResetScenario();

        /*
         * Generate the torpedo scenario
         *
         * Every torpedo in this _generation receives these exact same
         * position, rotation, velocity, and angular velocity values.
         */
        float randomDistance = Random.Range(_minDistance, _maxDistance);
        _sharedSpawnPosition = Random.onUnitSphere * randomDistance;
        _sharedSpawnRotation = Random.rotation;

        _sharedInitialVelocity = Random.insideUnitSphere.ToVector3d() * _torpedoMaxSpeed;
        _sharedInitialAngularVelocity = Random.insideUnitSphere * _torpedoMaxAngularSpeed;

        Debug.Log($"Starting generation {_generation + 1} {randomDistance}m away from target.");

        for (int i = 0; i < _populationSize; i++)
        {
            TuningTorpedo torpedo = _torpedoes[i];
            torpedo.fitness = 0f;

            ScaledTransform scaledTransform = torpedo.GetComponent<ScaledTransform>();

            scaledTransform.realPosition = _sharedSpawnPosition.ToVector3d();
            torpedo.scaledRigidbody.velocity = _sharedInitialVelocity;
            torpedo.scaledRigidbody.angularVelocity = _sharedInitialAngularVelocity;

            torpedo.gameObject.SetActive(true);
            torpedo.Activate(_target, 0.75f);
        }

        _numAlive = _populationSize;
        _generationStartTime = Time.time;
    }

    private void IgnoreCollisionsWithPrev(int index)
    {
        TuningTorpedo newTuningTorpedo = _torpedoes[index];
        Collider[] newColliders = newTuningTorpedo.GetComponentsInChildren<Collider>();
        ScaledCollider[] newScaledColliders = newTuningTorpedo.GetComponentsInChildren<ScaledCollider>();

        for (int i = 0; i < index; i++)
        {
            TuningTorpedo previousTuningTorpedo = _torpedoes[i];
            if (previousTuningTorpedo == null)
                continue;

            ScaledCollider[] previousScaledColliders = previousTuningTorpedo.GetComponentsInChildren<ScaledCollider>();
            foreach(ScaledCollider scaledCollider in newScaledColliders)
            {
                if (scaledCollider == null)
                    continue;
                foreach (ScaledCollider previousCollider in previousScaledColliders)
                {
                    scaledCollider.IgnoreCollider(previousCollider, true);
                }
            }

            Collider[] previousColliders = previousTuningTorpedo.GetComponentsInChildren<Collider>();

            foreach (Collider newCollider in newColliders)
            {
                if (newCollider == null)
                    continue;

                foreach (Collider previousCollider in previousColliders)
                {
                    if (previousCollider == null)
                        continue;

                    Physics.IgnoreCollision(newCollider, previousCollider, true);
                }
            }
        }
    }

    private void ResetScenario()
    {
        Time.timeScale = _timeScale;

        _target.scaledRigidbody
            .scaledTransform
            .realPosition = Vector3d.zero;

        _target.scaledRigidbody.velocity =
            Random.insideUnitSphere.ToVector3d() *
            _targetMaxSpeed;

        _target.scaledRigidbody.angularVelocity =
            Vector3.zero;

        _targetAcceleration =
            Random.insideUnitSphere.ToVector3d() *
            _targetMaxAcceleration;
    }

    private void UpdateTarget()
    {
        _target.scaledRigidbody.AddForce(
            _targetAcceleration,
            ForceMode.Acceleration
        );
    }

    private void EndGeneration()
    {
        EvaluateBestGenome();

        Debug.Log(
            $"Generation {_generation + 1} ended.\n" +
            $"Best Fitness: {_bestFitness:F2}\n" +
            $"P: {_bestP:F4}\n" +
            $"I: {_bestI:F4}\n" +
            $"D: {_bestD:F4}\n" +
            $"nC: {_bestNavConstant:F4}"
        );

        _generation++;

        if (_generation >= _maxGenerations)
        {
            Debug.Log("TuningTorpedo tuning complete.");
            return;
        }

        CreateNextGeneration();
        ResetGeneration();
    }

    private void EvaluateBestGenome()
    {
        int bestIndex = 0;

        for (int i = 1; i < _populationSize; i++)
        {
            if (_torpedoes[i].fitness > _torpedoes[bestIndex].fitness)
            {
                bestIndex = i;
            }
        }

        _bestFitness = _torpedoes[bestIndex].fitness;

        _bestP = _torpedoes[bestIndex].proportionalGain;
        _bestI = _torpedoes[bestIndex].integralGain;
        _bestD = _torpedoes[bestIndex].derivativeGain;
        _bestNavConstant = _torpedoes[bestIndex].navigationConstant;
    }

    private void CreateNextGeneration()
    {
        SortPopulationByFitness();

        int actualEliteCount = Mathf.Min(_eliteCount, _populationSize);

        for (int i = actualEliteCount; i < _populationSize; i++)
        {
            int parentA = TournamentSelect();
            int parentB = TournamentSelect();

            Genome child = Mutate(Crossover(parentA, parentB));

            _torpedoes[i].SetPIDGains(child.p, child.i, child.d);
            _torpedoes[i].navigationConstant = child.nC;
        }
    }

    private void SortPopulationByFitness()
    {
        for (int i = 0; i < _populationSize - 1; i++)
        {
            int bestIndex = i;

            for (int j = i + 1; j < _populationSize; j++)
            {
                if (_torpedoes[j].fitness > _torpedoes[bestIndex].fitness)
                {
                    bestIndex = j;
                }
            }

            if (bestIndex == i)
                continue;

            (_torpedoes[i], _torpedoes[bestIndex]) = (_torpedoes[bestIndex], _torpedoes[i]);
        }
    }

    private int TournamentSelect()
    {
        int bestIndex = Random.Range(0, _populationSize / 2);

        for (int i = 1; i < _tournamentSize; i++)
        {
            int candidateIndex = Random.Range(0, _populationSize / 2);

            if (_torpedoes[candidateIndex].fitness > _torpedoes[bestIndex].fitness)
            {
                bestIndex = candidateIndex;
            }
        }

        return bestIndex;
    }

    private Genome Crossover(int parentAindex, int parentBIndex)
    {
        TuningTorpedo parentA = _torpedoes[parentAindex];
        TuningTorpedo parentB = _torpedoes[parentBIndex];
        return new Genome(
            Random.value < 0.5f ? parentA.proportionalGain : parentB.proportionalGain,
            Random.value < 0.5f ? parentA.integralGain : parentB.integralGain,
            Random.value < 0.5f ? parentA.derivativeGain : parentB.derivativeGain,
            Random.value < 0.5f ? parentA.navigationConstant : parentB.navigationConstant
        );
    }

    private Genome Mutate(Genome genome, bool init = false)
    {
        float chance = init ? 0.9f : _mutationChance;
        float multiplier = init ? 1f : 3f;
        if (Random.value < chance)
        {
            genome.p += RandomGaussian() * _pMutationStrength * multiplier;
        }

        if (Random.value < chance)
        {
            genome.i += RandomGaussian() * _iMutationStrength * multiplier;
        }

        if (Random.value < chance)
        {
            genome.d += RandomGaussian() * _dMutationStrength * multiplier;
        }

        if (Random.value < chance)
        {
            genome.nC += RandomGaussian() * _nCMutationStrength * multiplier;
        }

        genome.p = Mathf.Max(0f, genome.p);
        genome.i = Mathf.Max(0f, genome.i);
        genome.d = Mathf.Max(0f, genome.d);
        genome.nC = Mathf.Clamp(genome.nC, _navigationConstantRange.x, _navigationConstantRange.y);

        return genome;
    }

    private float RandomGaussian()
    {
        float u1 = Mathf.Max(Random.value, 1e-7f);
        float u2 = Random.value;

        return Mathf.Sqrt(-2f * Mathf.Log(u1)) * Mathf.Sin(2f * Mathf.PI * u2);
    }

    public void OnTuningTorpedoHit(TuningTorpedo torpedo)
    {
        if (torpedo.killOnDetonate)
            _numAlive--;
        if (_numAlive <= 0)
        {
            EndGeneration();
        }
    }
}