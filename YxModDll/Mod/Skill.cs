using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace YxModDll.Mod
{
    public class Skill
    {
        public SkillType type;

        public float time = 0f;

        public Human human;
        public Skill(SkillType type_, Human human_)
        {
            type = type_;
            human = human_;
        }
    }
}
