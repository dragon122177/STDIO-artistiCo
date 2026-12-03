import unittest
from visual_library import selected_indices,visible_indices,TILE_H
class VisualTests(unittest.TestCase):
    def test_viewport(self):
        self.assertEqual(visible_indices(48,4,0,TILE_H),[0,1,2,3])
        self.assertEqual(visible_indices(48,4,TILE_H+1,TILE_H),list(range(4,12)))
        self.assertEqual(visible_indices(5,4,TILE_H,2*TILE_H),[4])
        self.assertEqual(visible_indices(0,4,0,300),[])
    def test_selection(self):
        self.assertEqual(selected_indices(set(),2,None),({2},2))
        self.assertEqual(selected_indices({2},4,2,True),({2,4},4))
        self.assertEqual(selected_indices({2},5,2,False,True),({2,3,4,5},2))
        self.assertEqual(selected_indices({2,4},4,4,True),({2},4))
