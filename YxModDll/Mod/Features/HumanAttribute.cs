using System.Collections.Generic;
using UnityEngine;

namespace YxModDll.Mod.Features
{
    public class HumanAttribute
    {
    	public bool fly;

    	public Vector3 point;

    	public int eState;

    	public float eTime;

    	public bool infected;

        public List<Skill> skills = new List<Skill>();

        public float cd;

    	public float scale = 1f;

    	public Vector3? hook;
    }
}
