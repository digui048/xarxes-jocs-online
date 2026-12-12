using UnityEngine;
using UnityEngine.UI;

// A row of buttons, one for each colour. The chosen one is bigger and has an outline
public class ColorPicker : MonoBehaviour
{
    const float ChosenScale = 1.2f;

    public Button[] buttons;

    public byte Chosen { get; private set; }

    void Awake()
    {
        for (int i = 0; i < buttons.Length; i++)
        {
            byte color = (byte)i;
            buttons[i].image.color = CapsuleColors.Get(color);
            buttons[i].onClick.AddListener(() => Choose(color));
        }
        Choose(0);
    }

    void Choose(byte color)
    {
        Chosen = color;
        for (int i = 0; i < buttons.Length; i++)
        {
            buttons[i].transform.localScale = Vector3.one * (i == color ? ChosenScale : 1f);
            buttons[i].GetComponent<Outline>().enabled = i == color;
        }
    }
}
