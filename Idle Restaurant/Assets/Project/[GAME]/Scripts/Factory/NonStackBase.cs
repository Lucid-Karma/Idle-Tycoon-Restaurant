using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class NonStackBase : PlaceableBase
{
    protected GameObject currentObject;
    private Transform foodSlot;

    // Food goes into an unscaled slot at this utensil's position rather than under the utensil itself:
    // some utensil objects are non-uniformly scaled (the oven is 1.41 × 0.01 × 1.15), and a rotated child
    // of a non-uniform parent gets sheared — the food mesh and its billboard bubble came out skewed.
    private Transform FoodSlot
    {
        get
        {
            if (foodSlot == null)
            {
                foodSlot = new GameObject(name + " FoodSlot").transform;
                foodSlot.SetPositionAndRotation(transform.position, transform.rotation);
            }
            return foodSlot;
        }
    }

    // Where the food sits (OvenDoor slides the oven's along with its tray).
    public Transform Slot => FoodSlot;

    public override void EnableCollider()
    {
        if(currentObject == null)
            placeableCollider.enabled = true;
    }

    // The food item on this utensil (currentObject is only its current visual).
    public EdibleBase Food { get; private set; }

    public override void UseFood(EdibleBase ingredient)
    {
        ingredient.SetPlaceable(this);
        Food = ingredient;
        currentObject = ingredient.SetFood();
        // Taken from its crate and put down in the same frame (the chef standing within reach of both), a new food has
        // not run Start yet and has no look: the pan saw nothing on it and never cooked (found 2026-12-04). Ask again.
        if (currentObject == null && isActiveAndEnabled) StartCoroutine(LookOnceStarted(ingredient));

        var food = ingredient.gameObject.transform;
        food.SetParent(FoodSlot, true);
        food.localPosition = Vector3.zero;
        food.localRotation = Quaternion.identity;
    }

    private IEnumerator LookOnceStarted(EdibleBase food)
    {
        yield return null;
        if (Food == food && currentObject == null && food != null) currentObject = food.SetFood();
    }

    public override void RemoveFood(EdibleBase ingredient)
    {
        currentObject = null;
        Food = null;
    }

    public override bool IsSuitable(EdibleBase ingredient)
    {
        return true;
    }

    public bool IsHaveFood()
    {
        if(currentObject == null)   return false;
        return true;
    }

    public Hamburger GetHamburger()
    {
        return currentObject.GetComponent<Hamburger>(); 
    }
}
