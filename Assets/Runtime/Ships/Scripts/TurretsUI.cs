using UnityEngine;
using UnityEngine.Serialization;
using System.Collections;

public class TurretsUI : MonoBehaviour
{
[FormerlySerializedAs("turretSystem")]
    [SerializeField]
    private TurretSystem _turretSystem;
[FormerlySerializedAs("shipModel")]
    [SerializeField]
    private Transform _shipModel;
[FormerlySerializedAs("panelUI")]
    [SerializeField]
    private GameObject _panelUI;
[FormerlySerializedAs("panelParent")]
    [SerializeField]
    private Transform _panelParent;
[FormerlySerializedAs("panelPrefab")]
    [SerializeField]
    private TurretPanel _panelPrefab;

    private IEnumerator Start()
    {
        yield return new WaitWhile(() => !_turretSystem.initialized);
        
        for (int i = 0; i < _turretSystem.turrets.Length; i++)
        {
            Turret turret = _turretSystem.turrets[i];

            TurretPanel turretPanel = Instantiate(_panelPrefab, _panelParent);
            turretPanel.Initialize(turret);
            turretPanel.name = "Turret Panel " + i;

            GameObject panelTurretModel = Instantiate(_turretSystem.turrets[i].UIModel, turretPanel.modelParent);
            panelTurretModel.transform.localScale = Vector3.one * 5f;
            Transform panelPlatformModel = panelTurretModel.transform.Find("Platform");

            GameObject shipTurretModel = Instantiate(_turretSystem.turrets[i].UIModel, _shipModel);
            Vector3 localPos = _turretSystem.transform.InverseTransformPoint(_turretSystem.turrets[i].transform.position);
            float inverseScaleX = 1f / _shipModel.localScale.x;
            float inverseScaleY = 1f / _shipModel.localScale.x;
            float inverseScaleZ = 1f / _shipModel.localScale.x;
            // offset.x *= inverseScaleX;
            // offset.y *= inverseScaleY;
            // offset.z *= inverseScaleZ;
            
            shipTurretModel.transform.localPosition = localPos;
            shipTurretModel.transform.localScale = new Vector3(inverseScaleX, inverseScaleY, inverseScaleZ);

            Transform shipPlatformModel = shipTurretModel.transform.Find("Platform");

            turretPanel.platformModels = new Transform[] {panelPlatformModel, shipPlatformModel};
            turretPanel.rotatingObjectModels = new Transform[] {panelPlatformModel.Find("Rotating Object"), shipPlatformModel.Find("Rotating Object")};
            turretPanel.GetMaterials(new GameObject[] {panelTurretModel, shipTurretModel});
            
            switch (turret.GetType().Name)
            {
                case "Turret":
                    turretPanel.title.text = "GUN" + (i + 1) + " INFO";
                    break;
                case "LaserTurret":
                    turretPanel.title.text = "LSR" + (i + 1) + " INFO";
                    break;
                case "RailGun":
                    turretPanel.title.text = "RLG" + (i + 1) + " INFO";
                    break;
            }
        }
    }

    public void EnableTurrets()
    {
        for (int i = 0; i < _turretSystem.turrets.Length; i++)
        {
            _turretSystem.turrets[i].SetActive(true);
        }
    }

    public void DisableTurrets()
    {
        for (int i = 0; i < _turretSystem.turrets.Length; i++)
        {
            _turretSystem.turrets[i].SetActive(false);
        }
    }

    public void TogglePanels()
    {
        _panelUI.SetActive(!_panelUI.activeSelf);
    }
}