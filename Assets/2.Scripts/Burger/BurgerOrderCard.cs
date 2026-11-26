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

        private BurgerIngredients displayedRecipe;
        private ServingSide displayedDeparture;
        private bool initialized;

        public void Show(BurgerIngredients recipe, ServingSide departure)
        {
            if (initialized && recipe == displayedRecipe && departure == displayedDeparture) return;
            initialized = true;
            displayedRecipe = recipe;
            displayedDeparture = departure;

            int count = 0;
            for (int i = 0; i < ingredientSprites.Length; i++)
            {
                // Present the required ingredients in the order this trip encounters their stations.
                int station = departure == ServingSide.Left ? i : ingredientSprites.Length - 1 - i;
                if ((recipe & (BurgerIngredients)(1 << station)) == 0) continue;
                slots[count].sprite = ingredientSprites[station];
                count++;
            }

            for (int i = 0; i < slots.Length; i++) slots[i].gameObject.SetActive(i < count);
            for (int i = 0; i < arrows.Length; i++) arrows[i].gameObject.SetActive(i + 1 < count);
        }
    }
}
