using JJJJ.ChapterA.StageA02;
using UnityEngine;
using UnityEngine.UI;

namespace JumpJumpJumpJump.Burger
{
    public sealed class BurgerOrderCard : MonoBehaviour
    {
        [SerializeField] private Image[] slots;
        [SerializeField] private Image[] arrows;
        [SerializeField] private Sprite[] ingredientSprites;

        private ushort displayedRecipe;
        private bool initialized;

        public void Show(ushort recipe)
        {
            if (initialized && recipe == displayedRecipe) return;
            initialized = true;
            displayedRecipe = recipe;

            int count = 0;
            for (int i = 0; i < ingredientSprites.Length; i++)
            {
                for (int copy = 0; copy < BurgerStageRules.Count(recipe, i) && count < slots.Length; copy++)
                    slots[count++].sprite = ingredientSprites[i];
            }

            for (int i = 0; i < slots.Length; i++) slots[i].gameObject.SetActive(i < count);
            foreach (var arrow in arrows) arrow.gameObject.SetActive(false);
        }
    }
}
