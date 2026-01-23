using UnityEngine;
using UnityEngine.UI;

public class ThemePopup : MonoBehaviour
{
    public Button gryffindorButton;
    public Button slytherinButton;
    public Button ravenclawButton;
    public Button hufflepuffButton;
    public Button confirmButton;

    ThemeManager _manager;

    void Awake()
    {
        Hide();
    }

    public void Show(ThemeManager manager)
    {
        _manager = manager;

        gryffindorButton.onClick.RemoveAllListeners();
        slytherinButton.onClick.RemoveAllListeners();
        ravenclawButton.onClick.RemoveAllListeners();
        hufflepuffButton.onClick.RemoveAllListeners();
        confirmButton.onClick.RemoveAllListeners();

        gryffindorButton.onClick.AddListener(() => _manager.ToggleHouse(ThemeManager.House.Gryffindor));
        slytherinButton.onClick.AddListener(() => _manager.ToggleHouse(ThemeManager.House.Slytherin));
        ravenclawButton.onClick.AddListener(() => _manager.ToggleHouse(ThemeManager.House.Ravenclaw));
        hufflepuffButton.onClick.AddListener(() => _manager.ToggleHouse(ThemeManager.House.Hufflepuff));

        confirmButton.onClick.AddListener(() => _manager.Confirm());

        gameObject.SetActive(true);
    }

    public void Hide()
    {
        gameObject.SetActive(false);
    }
}
